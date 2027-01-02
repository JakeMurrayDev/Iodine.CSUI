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
        ref var ed = ref field.Store.EditorRef(EditorOf(field, "passes keys").Id);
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
        ref var ed = ref field.Store.EditorRef(EditorOf(field, "filters edits").Id);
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
        ref var ed = ref field.Store.EditorRef(EditorOf(field, "changes its text").Id);
        ed.Changed = ed.Changed is { } earlier ? earlier + changed : changed;
        return field;
    }

    /// <summary>Makes a text field or text area read-only: its text can be selected and copied, not changed.</summary>
    /// <remarks>
    /// Focus, the caret, selection, copy and select all keep working; typing, erasing, cut, paste, undo, an input method
    /// and assistive technology change nothing, and no input method opens. The node holds
    /// <see cref="NodeStates.ReadOnly"/>, which assistive technology hears.
    /// </remarks>
    /// <param name="field">The text field or text area.</param>
    /// <param name="readOnly"><see langword="true"/> to make it read-only; <see langword="false"/> to make it editable.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a text field or text area.</exception>
    public static Node ReadOnly(this Node field, bool readOnly = true)
    {
        var editor = EditorOf(field, "is read-only");
        field.Store.Declare(editor, Declared.ReadOnly);
        field.Store.SetReadOnly(editor.Id, readOnly);
        return field;
    }

    /// <summary>Binds whether a text field or text area is read-only.</summary>
    /// <remarks>See <see cref="ReadOnly(Node, bool)"/>.</remarks>
    /// <param name="field">The text field or text area.</param>
    /// <param name="readOnly">Returns whether it is read-only; it runs again when the signals it reads change.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a text field or text area.</exception>
    public static Node ReadOnly(this Node field, Func<bool> readOnly)
    {
        field.Store.Declare(EditorOf(field, "is read-only"), Declared.ReadOnly, readOnly, static (n, v) => n.Store.SetReadOnly(n.Id, v));
        return field;
    }

    /// <summary>Says what a text field or text area holds, so that a system with an on-screen keyboard helps with typing it.</summary>
    /// <remarks>
    /// On an iPhone or iPad it chooses the keyboard and what its return key says, turns capitals and corrections on or off, and has
    /// the system offer a saved address, a password or a code from a message. What the field holds is usually enough to say; the
    /// other values override what follows from it. A desktop has no use for most of it. The last call counts.
    /// </remarks>
    /// <param name="field">The text field or text area.</param>
    /// <param name="content">What it holds.</param>
    /// <param name="keyboard">The on-screen keyboard.</param>
    /// <param name="returnKey">What the keyboard's return key says. <see cref="ReturnKey.Next"/> also goes to the next field, unless a handler takes Enter.</param>
    /// <param name="capitalization">Which letters become capital by themselves.</param>
    /// <param name="correction">Whether what is typed is corrected.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a text field or text area.</exception>
    public static Node Traits(this Node field, TextContent content = TextContent.Unspecified, TextKeyboard keyboard = TextKeyboard.Default,
        ReturnKey returnKey = ReturnKey.Default, TextCapitalization capitalization = TextCapitalization.Default, TextCorrection correction = TextCorrection.Default) =>
        field.Traits(new TextTraits(content, keyboard, returnKey, capitalization, correction));

    /// <summary>Says what a text field or text area holds, so that a system with an on-screen keyboard helps with typing it.</summary>
    /// <remarks>See <see cref="Traits(Node, TextContent, TextKeyboard, ReturnKey, TextCapitalization, TextCorrection)"/>.</remarks>
    /// <param name="field">The text field or text area.</param>
    /// <param name="traits">What the field says of its text.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a text field or text area.</exception>
    public static Node Traits(this Node field, TextTraits traits)
    {
        ref var ed = ref field.Store.EditorRef(EditorOf(field, "holds typed text").Id);
        if (ed.Traits != traits)
        {
            ed.Traits = traits;
            field.Store.TextInputVersion++;
        }

        return field;
    }

    /// <summary>Limits how much a text field or text area holds, counted in graphemes: what a person sees as characters.</summary>
    /// <remarks>
    /// Typing past the limit is refused, and a paste is cut to what fits. Text set from code is kept whole.
    /// </remarks>
    /// <param name="field">The text field or text area.</param>
    /// <param name="graphemes">The most graphemes it holds, or 0 for no limit.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a text field or text area.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="graphemes"/> is negative.</exception>
    public static Node MaxLength(this Node field, int graphemes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(graphemes);
        field.Store.EditorRef(EditorOf(field, "has a length limit").Id).MaxLength = graphemes;
        return field;
    }

    /// <summary>Shows a password field's text as it is, or masks it again.</summary>
    /// <remarks>The caret and selection stay where they were in the text. Copy and cut stay refused either way.</remarks>
    /// <param name="field">The password field.</param>
    /// <param name="revealed"><see langword="true"/> to show the text; <see langword="false"/> to mask it.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a password field.</exception>
    public static Node Revealed(this Node field, bool revealed)
    {
        var secret = SecretOf(field);
        field.Store.Declare(secret, Declared.Revealed);
        field.Store.RevealSecret(secret.Id, revealed);
        return field;
    }

    /// <summary>Binds whether a password field shows its text, for a button that shows the password.</summary>
    /// <remarks>See <see cref="Revealed(Node, bool)"/>.</remarks>
    /// <param name="field">The password field.</param>
    /// <param name="revealed">Returns whether the text shows; it runs again when the signals it reads change.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a password field.</exception>
    public static Node Revealed(this Node field, Func<bool> revealed)
    {
        field.Store.Declare(SecretOf(field), Declared.Revealed, revealed, static (n, v) => n.Store.RevealSecret(n.Id, v));
        return field;
    }

    /// <summary>
    /// Makes a password field bound both ways to a signal: it shows a mask character for each character typed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The field shows the platform's mask (<see cref="PlatformConventions.MaskCharacter"/>) for each grapheme, and
    /// the caret, selection and pointer move over the mask. Copy and cut are refused, input methods and the OS's
    /// suggestions stay off while it has focus, and on macOS secure keyboard entry keeps other processes from reading
    /// the keys. Assistive technology hears a password field, with the mask as its value. It keeps no undo.
    /// </para>
    /// <para>
    /// Each edit makes one string for the signal; use
    /// <see cref="SecureField(string, string?, Action{ReadOnlySpan{char}}?, TextFieldColors?)"/> to read the
    /// characters in place instead. <see cref="Revealed(Node, Func{bool})"/> shows the text.
    /// </para>
    /// </remarks>
    /// <param name="value">The signal holding the password.</param>
    /// <param name="placeholder">The text shown while the field is empty, or <see langword="null"/> for none.</param>
    /// <param name="colors">Fixed colors, or <see langword="null"/> to follow the theme.</param>
    /// <returns>The new field.</returns>
    public static Node SecureField(Signal<string> value, string? placeholder = null, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var field = store.NewSecureField(value.Peek(), placeholder, colors);
        store.BindField(field, value, null);
        Reactive.Bind(field, value, static (n, s) => n.Text = s);
        return field;
    }

    /// <summary>Makes a password field starting with a text.</summary>
    /// <remarks>
    /// <paramref name="changed"/> is told of every edit with the password's characters in place, so typing makes no
    /// string; the span is valid only during the call. See
    /// <see cref="SecureField(Signal{string}, string?, TextFieldColors?)"/> for what the field does.
    /// </remarks>
    /// <param name="text">The password the field starts with.</param>
    /// <param name="placeholder">The text shown while the field is empty, or <see langword="null"/> for none.</param>
    /// <param name="changed">Gets the password's characters after each edit, or <see langword="null"/> for no handler.</param>
    /// <param name="colors">Fixed colors, or <see langword="null"/> to follow the theme.</param>
    /// <returns>The new field.</returns>
    public static Node SecureField(string text = "", string? placeholder = null, Action<ReadOnlySpan<char>>? changed = null, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var field = store.NewSecureField(text, placeholder, colors);
        if (changed != null)
        {
            store.BindField(field, null, changed);
        }

        return field;
    }

    /// <summary>Makes a text field edit a value the app keeps elsewhere, such as a property of a record: it holds the draft, and hands it over once it is finished.</summary>
    /// <param name="field">The text field or text area, or a box that stands for one (<see cref="NodeExtensions.StandsFor"/>).</param>
    /// <param name="value">The value the field shows, read as a signal.</param>
    /// <param name="commit">Takes the finished text. It is called only for a text other than the value.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <remarks>
    /// <para>The draft is committed as focus leaves the field, on Enter in a field of one line, as the form around it is submitted,
    /// and when the field is removed or its window closes. Enter then goes on to the nodes around the field, so a form can submit. Escape takes an edited field back to the
    /// value, and goes on to the nodes around it when there is nothing to take back. The window ceasing to be the active one
    /// commits nothing, as the field keeps its focus.</para>
    /// <para>After a commit the field shows <paramref name="value"/>, so an app that trims the text, or refuses it, shows
    /// what it kept. One that saves over a network should change its value at once. If <paramref name="commit"/> throws, the draft
    /// stays as it was; where the field is going, the error goes to the boundary around it, or is thrown once the rest is
    /// gone.</para>
    /// <para>When the value changes elsewhere, the field shows it, unless it holds a draft: then what the person types stays, and is
    /// committed over the new value, which Escape shows instead. A field that is to show another record should be built anew for it, so that
    /// its draft goes to the record it was typed for. In a <see cref="Iodine.CSUI.VirtualList{T}"/> it needn't be: the draft goes to the row's item
    /// before the row is given another. Called again for the same field, the last call counts.</para>
    /// <para>In a <see cref="FormField"/>, a draft with an error isn't committed: it stays in the field, with its error, until it
    /// is put right, and Enter goes no further. To check the draft, bind the field to a signal, which then holds it, and read that in
    /// <see cref="FormField.Validate"/>. A check that reads only the value finds what is wrong with the one there was before, which
    /// the draft may put right: the draft is committed, and the new value is checked.</para>
    /// <code>
    /// var draft = Signal("");
    /// var name = new FormField("name") { Validate = () => draft.Value.Length == 0 ? "Enter a name" : null };
    /// name.Control(TextField(draft).Commits(() => person.Value.Name, Rename), () => draft.Value);
    /// </code>
    /// <para>In a dialog that can be canceled, bind the field to a signal and read it when the dialog is accepted: this field
    /// would commit as the dialog goes.</para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a text field or text area.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="commit"/> is <see langword="null"/>.</exception>
    public static Node Commits(this Node field, Func<string> value, Action<string> commit)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(commit);
        _ = new FieldDraft(EditorOf(field, "commits its text"), value, commit);
        return field;
    }

    /// <summary>The text field or area a node is, or stands for.</summary>
    static Node EditorOf(Node field, string what)
    {
        var store = field.Store;
        var editor = store.ControlOf(field);
        if ((store.Ui[store.Check(editor)].Flags & UiFlags.Editor) == 0)
        {
            throw new ArgumentException($"Iodine: Only a text field or text area {what}.", nameof(field));
        }

        return editor;
    }

    static Node SecretOf(Node field)
    {
        var store = field.Store;
        var editor = store.ControlOf(field);
        int id = store.Check(editor);
        if ((store.Ui[id].Flags & UiFlags.Editor) == 0 || store.EditorRef(id).Secret == null)
        {
            throw new ArgumentException("Iodine: Only a password field shows or masks its text.", nameof(field));
        }

        return editor;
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
    /// It fills the width of a column, as any box does. Where nothing gives it a width, as in a row, it is 240 px wide, or
    /// narrower if there is less room, whatever it holds.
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
    /// <paramref name="rows"/> sets its height in lines of the default text size; <c>.H(…)</c> overrides it. With
    /// <c>.H(Length.Auto).MaxH(…)</c> it grows with its text up to that height, then scrolls. It fills the width of a
    /// column, as any box does, and is 320 px wide where nothing gives it a width.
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
