namespace Iodine.CSUI;

/// <summary>Represents a function that completes what a person types in a text field.</summary>
/// <param name="typed">The field's text as it would be with only what was typed. It is valid only during the call.</param>
/// <returns>
/// The whole text the field is to show, or <see langword="null"/> to complete nothing. It is as long as
/// <paramref name="typed"/> or longer, and its start stands for what was typed, in the spelling the field is to have.
/// </returns>
public delegate string? FieldCompletion(ReadOnlySpan<char> typed);

internal sealed partial class UiStore
{
    /// <summary>
    /// Type text at the end of a field that completes, and with it the rest of the whole text its function gives, selected.
    /// Returns false, having changed nothing, where there is nothing to complete or the field's filter refuses it.
    /// </summary>
    /// <remarks>
    /// The caret stays where the person types, which a narrow field then shows, and the selection ends at the text's. It is made
    /// without closing the undo step, so what is typed over it goes on with the step (see <see cref="UndoHistory"/>).
    /// </remarks>
    bool InsertCompleted(int box, ReadOnlySpan<char> typed)
    {
        ref var ed = ref EditorRef(box);
        if (ed.Completes is not { } complete || ed.ReadOnly)
        {
            return false;
        }

        var chars = LineChars(ed.Line);
        int start = ed.SelectionStart, caret = start + typed.Length;
        if (ed.SelectionEnd != chars.Length)
        {
            return false;
        }

        int at = _scratchLength;
        ScratchReserve(caret);
        var next = _scratch.AsSpan(at, caret);
        chars[..start].CopyTo(next);
        typed.CopyTo(next[start..]);
        _scratchLength += caret;
        string? whole;
        try { whole = complete(next); }
        finally { _scratchLength = at; }
        if (whole is null || whole.Length < caret || TextBoundaries.Floor(whole, caret) != caret || HasControl(whole))
        {
            return false;
        }

        ed = ref EditorRef(box);
        chars = LineChars(ed.Line);
        int from = chars[..start].CommonPrefixLength(whole);
        from = TextBoundaries.Floor(whole, from);
        var insert = whole.AsSpan(from);
        return (ed.MaxLength == 0 || Fit(chars, from, chars.Length, insert, ed.MaxLength).Length == insert.Length)
            && Replace(box, from, chars.Length, insert, EditKind.Typing, EditSource.Typing, caret: caret);
    }

    static bool HasControl(string text)
    {
        foreach (char c in text)
        {
            if (char.IsControl(c))
            {
                return true;
            }
        }

        return false;
    }
}

public static partial class UI
{
    /// <summary>
    /// Completes what is typed at the end of a text field: the field shows the whole text a function gives for it, with what
    /// was added selected, so that typing on replaces it.
    /// </summary>
    /// <remarks>
    /// <para>The function is asked after each character typed at the end of the text, an input method's result included. It
    /// isn't asked as text is erased, pasted or composed, or typed before the end, so Backspace takes the added part off and
    /// it stays off until more is typed. The caret stays where the person types.</para>
    /// <para>The completed text is the field's text: <see cref="OnTextChange"/> hears it once, a signal the field is bound to
    /// holds it, and leaving the field keeps it. <see cref="FilterEdits"/> is asked about it, and if it is refused, about what
    /// was typed alone. Undo takes back what was typed in a row together with what was added on the way.</para>
    /// <para>A text longer than the field's <see cref="MaxLength"/> isn't shown, nor one with a line break.</para>
    /// <code>
    /// string[] units = ["hours", "days", "weeks"];
    /// TextField(unit).Completes(typed =>
    /// {
    ///     foreach (string name in units)
    ///     {
    ///         if (name.AsSpan().StartsWith(typed, StringComparison.OrdinalIgnoreCase))
    ///         {
    ///             return name;
    ///         }
    ///     }
    ///
    ///     return null;
    /// });
    /// </code>
    /// </remarks>
    /// <param name="field">The text field.</param>
    /// <param name="complete">Gives the whole text for what is typed, or <see langword="null"/>. It replaces an earlier one.</param>
    /// <returns><paramref name="field"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is not a text field of one line, or is one that hides its text.</exception>
    public static Node Completes(this Node field, FieldCompletion complete)
    {
        var store = field.Store;
        int id = store.Check(store.ControlOf(field));
        if ((store.Ui[id].Flags & UiFlags.Editor) == 0 || store.EditorRef(id) is { Multiline: true } or { Secret: not null })
        {
            throw new ArgumentException("Iodine: Only a text field of one line that shows its text completes what is typed.", nameof(field));
        }

        store.EditorRef(id).Completes = complete;
        return field;
    }
}
