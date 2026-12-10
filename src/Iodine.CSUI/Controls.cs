namespace Iodine.CSUI;

public static partial class UI
{
    /// <summary>
    /// Have a text field leave the keys <paramref name="passes"/> picks to its key handlers and the nodes around it,
    /// instead of editing with them. It is asked before the field acts, with the field's selection and length: a
    /// toolbar takes the arrow that would go past the end of its field's text, and the field the rest.
    /// </summary>
    public static Node PassKeys(this Node field, FieldKeyFilter passes)
    {
        var store = field.Store;
        int id = store.Check(field);
        if ((store.Ui[id].Flags & UiFlags.Editor) == 0) throw new ArgumentException("Only a text field or text area passes keys.", nameof(field));
        store.EditorRef(id).Passes = passes;
        return field;
    }

    /// <summary>
    /// A single-line text field bound both ways to <paramref name="value"/>: typing sets the signal, and
    /// setting the signal replaces the text. Each edit makes one string for the signal; use
    /// <see cref="TextField(string, string?, Action{ReadOnlySpan{char}}?, TextFieldColors?)"/> to read the
    /// characters in place instead.
    /// <para>The field is a focusable box holding the line. It handles caret movement by grapheme, word
    /// and line, selection by keyboard and pointer (double click selects a word, triple the line), cut,
    /// copy, paste and select all, and undo and redo (a run of typing undoes as one step). An input method's
    /// text in progress shows underlined in place. Keys it leaves alone (Enter, Escape, Tab) go on to the
    /// box's own <c>OnKeyDown</c> and its ancestors'.</para>
    /// <para>Its colours come from the theme where it is built (<see cref="TextFieldColors.FromTheme"/>) and follow
    /// it, a provided one included. Pass <paramref name="colors"/> to fix them instead.</para>
    /// </summary>
    public static Node TextField(Signal<string> value, string? placeholder = null, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var field = store.NewField(value.Peek(), placeholder, colors);
        store.BindField(field, value, null);
        // Starting from the current value, the binding's first run finds it in place and changes nothing.
        Reactive.Bind(field, value, static (n, s) => n.Text = s);
        return field;
    }

    /// <summary>
    /// A single-line text field starting with <paramref name="text"/>. <paramref name="changed"/> is told of
    /// every edit with the field's characters in place, so typing makes no string; the span is valid only
    /// during the call. Read the text later with <see cref="Node.Text"/>.
    /// </summary>
    public static Node TextField(string text = "", string? placeholder = null, Action<ReadOnlySpan<char>>? changed = null, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var field = store.NewField(text, placeholder, colors);
        if (changed != null) store.BindField(field, null, changed);
        return field;
    }

    /// <summary>
    /// A multi-line text area bound both ways to <paramref name="value"/>. Its text wraps at the area's
    /// width, and the area scrolls (with the wheel, and to keep the caret in view). <paramref name="rows"/>
    /// sets its height in lines of the default text size; <c>.H(…)</c> overrides it.
    /// <para>Besides what a <see cref="TextField(Signal{string}, string?, TextFieldColors?)"/> does, Enter
    /// starts a new line, Up and Down move between visual lines keeping the caret's column, Home and End go
    /// to the ends of the visual line (with the platform's primary modifier, of the text), Page Up and Page
    /// Down move by the visible height, and a triple click selects a paragraph.</para>
    /// </summary>
    public static Node TextArea(Signal<string> value, string? placeholder = null, int rows = 4, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var area = store.NewTextArea(value.Peek(), placeholder, colors, rows);
        store.BindField(area, value, null);
        Reactive.Bind(area, value, static (n, s) => n.Text = s);
        return area;
    }

    /// <summary>
    /// A multi-line text area starting with <paramref name="text"/>. <paramref name="changed"/> is told of
    /// every edit with the characters in place (the span is valid only during the call).
    /// </summary>
    public static Node TextArea(string text = "", string? placeholder = null, int rows = 4, Action<ReadOnlySpan<char>>? changed = null, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var area = store.NewTextArea(text, placeholder, colors, rows);
        if (changed != null) store.BindField(area, null, changed);
        return area;
    }

    /// <summary>
    /// A text area whose text carries formats: bold, italic, underline, strikethrough, a colour, a size and a
    /// font family, on any stretch of it. Typed text takes the format of the text before the caret; its
    /// <see cref="Node.Formatting"/> commands change the selection's (Primary+B, I and U toggle bold, italic
    /// and underline), and undo steps back through them with the typing. Lines are as tall as their largest
    /// text needs. <paramref name="changed"/> is told of every edit to the characters, in place; read the
    /// formats from <see cref="TextFormatting.Runs"/>, and set text with formats with
    /// <see cref="TextFormatting.SetText"/>. Copying and pasting within the app keep formats; text from
    /// elsewhere comes in plain, in the format typing would take.
    /// </summary>
    public static Node RichTextArea(string text = "", string? placeholder = null, int rows = 6, Action<ReadOnlySpan<char>>? changed = null, TextFieldColors? colors = null)
    {
        var store = UiStore.Current;
        var area = store.NewRichTextArea(text, placeholder, colors, rows);
        if (changed != null) store.BindField(area, null, changed);
        return area;
    }
}
