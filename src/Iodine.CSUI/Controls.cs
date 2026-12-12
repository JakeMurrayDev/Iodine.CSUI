namespace Iodine.CSUI;

public static partial class UI
{
    /// <summary>
    /// Makes a text field leave the keys a filter picks to its key handlers and the nodes around it, instead of editing
    /// with them.
    /// </summary>
    /// <remarks>
    /// The filter is asked before the field acts, with the field's selection and length: a toolbar takes the arrow that
    /// would go past the end of its field's text, and the field the rest. Filters add up: a key passes if any of them
    /// passes it.
    /// </remarks>
    /// <param name="field">The text field or text area.</param>
    /// <param name="passes">Picks the keys the field leaves to the nodes around it.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a text field or text area.</exception>
    public static Node PassKeys(this Node field, FieldKeyFilter passes)
    {
        var store = field.Store;
        int id = store.Check(field);
        if ((store.Ui[id].Flags & UiFlags.Editor) == 0)
        {
            throw new ArgumentException("Iodine: Only a text field or text area passes keys.", nameof(field));
        }

        ref var ed = ref store.EditorRef(id);
        ed.Passes = ed.Passes is { } earlier
            ? (in KeyDownEvent key, int anchor, int caret, int length) => passes(key, anchor, caret, length) || earlier(key, anchor, caret, length)
            : passes;
        return field;
    }

    /// <summary>Asks a filter before each edit to a text field or text area, and refuses the edits it turns down.</summary>
    /// <remarks>
    /// <para>
    /// The filter is asked about edits typed, erased, cut, pasted, from an input method or from assistive technology.
    /// For an edit it returns <see langword="false"/> for, the text, caret and selection stay, and the field's listeners
    /// hear nothing.
    /// </para>
    /// <para>
    /// A number field refuses letters this way; a field that takes over an edit (a one-time-code slot spreading a paste
    /// over the slots) refuses it and makes its own change. Filters add up: the one added last is asked first, and every
    /// one must accept.
    /// </para>
    /// </remarks>
    /// <param name="field">The text field or text area.</param>
    /// <param name="accepts">Decides whether an edit is made.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a text field or text area.</exception>
    public static Node FilterEdits(this Node field, FieldEditFilter accepts)
    {
        var store = field.Store;
        int id = store.Check(field);
        if ((store.Ui[id].Flags & UiFlags.Editor) == 0)
        {
            throw new ArgumentException("Iodine: Only a text field or text area filters edits.", nameof(field));
        }

        ref var ed = ref store.EditorRef(id);
        ed.Filter = ed.Filter is { } earlier
            ? (text, start, end, insert, source) => accepts(text, start, end, insert, source) && earlier(text, start, end, insert, source)
            : accepts;
        return field;
    }

    /// <summary>Calls a handler after each edit a user makes to a text field or text area, with its characters in place.</summary>
    /// <remarks>
    /// Edits are typing, erasing, cut, paste, an input method, undo and assistive technology. No string is made: the
    /// span is valid only during the call. Text set from code is not reported. Handlers add up.
    /// </remarks>
    /// <param name="field">The text field or text area.</param>
    /// <param name="changed">Gets the field's characters after each edit.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a text field or text area.</exception>
    public static Node OnTextChange(this Node field, Action<ReadOnlySpan<char>> changed)
    {
        var store = field.Store;
        int id = store.Check(field);
        if ((store.Ui[id].Flags & UiFlags.Editor) == 0)
        {
            throw new ArgumentException("Iodine: Only a text field or text area changes its text.", nameof(field));
        }

        ref var ed = ref store.EditorRef(id);
        ed.Changed = ed.Changed is { } earlier ? earlier + changed : changed;
        return field;
    }

    /// <summary>
    /// Makes a single-line text field bound both ways to a signal: typing sets the signal, and setting the signal
    /// replaces the text.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each edit makes one string for the signal; use
    /// <see cref="TextField(string, string?, Action{ReadOnlySpan{char}}?, TextFieldColors?)"/> to read the characters in
    /// place instead.
    /// </para>
    /// <para>
    /// The field is a focusable box holding the line. It handles caret movement by grapheme, word and line, selection by
    /// keyboard and pointer (double click selects a word, triple the line), cut, copy, paste and select all, and undo and
    /// redo (a run of typing undoes as one step). An input method's text in progress shows underlined in place. Keys it
    /// leaves alone (Enter, Escape, Tab) go on to the box's own <c>OnKeyDown</c> and its ancestors'.
    /// </para>
    /// <para>
    /// Its colors come from the theme where it is built (<see cref="TextFieldColors.FromTheme"/>) and follow it, a
    /// provided one included. Pass <paramref name="colors"/> to fix them instead.
    /// </para>
    /// </remarks>
    /// <param name="value">The signal holding the text.</param>
    /// <param name="placeholder">The text shown while the field is empty, or <see langword="null"/> for none.</param>
    /// <param name="colors">Fixed colors, or <see langword="null"/> to follow the theme.</param>
    /// <returns>The new field.</returns>
    public static Node TextField(Signal<string> value, string? placeholder = null, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var field = store.NewField(value.Peek(), placeholder, colors);
        store.BindField(field, value, null);
        Reactive.Bind(field, value, static (n, s) => n.Text = s);
        return field;
    }

    /// <summary>Makes a single-line text field starting with a text.</summary>
    /// <remarks>
    /// <paramref name="changed"/> is told of every edit with the field's characters in place, so typing makes no string;
    /// the span is valid only during the call. Read the text later with <see cref="Node.Text"/>.
    /// </remarks>
    /// <param name="text">The text the field starts with.</param>
    /// <param name="placeholder">The text shown while the field is empty, or <see langword="null"/> for none.</param>
    /// <param name="changed">Gets the field's characters after each edit, or <see langword="null"/> for no handler.</param>
    /// <param name="colors">Fixed colors, or <see langword="null"/> to follow the theme.</param>
    /// <returns>The new field.</returns>
    public static Node TextField(string text = "", string? placeholder = null, Action<ReadOnlySpan<char>>? changed = null, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var field = store.NewField(text, placeholder, colors);
        if (changed != null)
        {
            store.BindField(field, null, changed);
        }

        return field;
    }

    /// <summary>Makes a multi-line text area bound both ways to a signal.</summary>
    /// <remarks>
    /// <para>
    /// Its text wraps at the area's width, and the area scrolls, with the wheel and to keep the caret in view.
    /// <paramref name="rows"/> sets its height in lines of the default text size; <c>.H(…)</c> overrides it.
    /// </para>
    /// <para>
    /// Besides what a <see cref="TextField(Signal{string}, string?, TextFieldColors?)"/> does, Enter starts a new line,
    /// Up and Down move between visual lines keeping the caret's column, Home and End go to the ends of the visual line
    /// (with the platform's primary modifier, of the text), Page Up and Page Down move by the visible height, and a
    /// triple click selects a paragraph.
    /// </para>
    /// </remarks>
    /// <param name="value">The signal holding the text.</param>
    /// <param name="placeholder">The text shown while the area is empty, or <see langword="null"/> for none.</param>
    /// <param name="rows">The area's height, in lines of the default text size.</param>
    /// <param name="colors">Fixed colors, or <see langword="null"/> to follow the theme.</param>
    /// <returns>The new text area.</returns>
    public static Node TextArea(Signal<string> value, string? placeholder = null, int rows = 4, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var area = store.NewTextArea(value.Peek(), placeholder, colors, rows);
        store.BindField(area, value, null);
        Reactive.Bind(area, value, static (n, s) => n.Text = s);
        return area;
    }

    /// <summary>Makes a multi-line text area starting with a text.</summary>
    /// <remarks>
    /// <paramref name="changed"/> is told of every edit with the characters in place; the span is valid only during the
    /// call.
    /// </remarks>
    /// <param name="text">The text the area starts with.</param>
    /// <param name="placeholder">The text shown while the area is empty, or <see langword="null"/> for none.</param>
    /// <param name="rows">The area's height, in lines of the default text size.</param>
    /// <param name="changed">Gets the area's characters after each edit, or <see langword="null"/> for no handler.</param>
    /// <param name="colors">Fixed colors, or <see langword="null"/> to follow the theme.</param>
    /// <returns>The new text area.</returns>
    public static Node TextArea(string text = "", string? placeholder = null, int rows = 4, Action<ReadOnlySpan<char>>? changed = null, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var area = store.NewTextArea(text, placeholder, colors, rows);
        if (changed != null)
        {
            store.BindField(area, null, changed);
        }

        return area;
    }

    /// <summary>
    /// Makes a text area whose text carries formats: bold, italic, underline, strikethrough, a color, a size and a font
    /// family, on any stretch of it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Typed text takes the format of the text before the caret. The area's <see cref="Node.Formatting"/> commands
    /// change the selection's format (Primary+B, I and U toggle bold, italic and underline), and undo steps back through
    /// them with the typing. Lines are as tall as their largest text needs.
    /// </para>
    /// <para>
    /// <paramref name="changed"/> is told of every edit to the characters, in place; read the formats from
    /// <see cref="TextFormatting.Runs"/>, and set text with formats with <see cref="TextFormatting.SetText"/>. Copying
    /// and pasting within the app keep formats; text from elsewhere comes in plain, in the format typing would take.
    /// </para>
    /// </remarks>
    /// <param name="text">The text the area starts with.</param>
    /// <param name="placeholder">The text shown while the area is empty, or <see langword="null"/> for none.</param>
    /// <param name="rows">The area's height, in lines of the default text size.</param>
    /// <param name="changed">Gets the area's characters after each edit, or <see langword="null"/> for no handler.</param>
    /// <param name="colors">Fixed colors, or <see langword="null"/> to follow the theme.</param>
    /// <returns>The new rich text area.</returns>
    public static Node RichTextArea(string text = "", string? placeholder = null, int rows = 6, Action<ReadOnlySpan<char>>? changed = null, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var area = store.NewRichTextArea(text, placeholder, colors, rows);
        if (changed != null)
        {
            store.BindField(area, null, changed);
        }

        return area;
    }
}
