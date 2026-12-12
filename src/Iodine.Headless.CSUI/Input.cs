using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A text input: a text field (or text area) whose value is a string signal, asked before each edit its user makes.
/// The field itself does the editing (caret, selection, clipboard, undo, input methods); the input keeps the value, says
/// each edit's cause to <see cref="OnChange"/>, which can refuse it, and carries the field's disabled state.
/// <code>
/// var name = new Input { OnChange = (v, ref d) => { if (v.Length > 20) d.Cancel(); } };
/// name.Root(TextField(placeholder: "Name"));
/// </code>
/// </summary>
public sealed class Input
{
    readonly Signal<string> _value;
    string? _accepted;   // the text an accepted edit makes, made once for the handler and kept for the signal

    /// <summary>An input that keeps its own value, starting at <paramref name="defaultValue"/>.</summary>
    public Input(string defaultValue = "") : this(Signal(defaultValue)) { }

    /// <summary>An input whose value is <paramref name="value"/>: it shows that signal's text and sets it on each edit.</summary>
    public Input(Signal<string> value) => _value = value;

    /// <summary>Its text. Read as a signal.</summary>
    public string Value => _value.Value;

    /// <summary>The field the input was made from; <c>default</c> until <see cref="Root"/>.</summary>
    public Node Control { get; private set; }

    /// <summary>Whether it is disabled: it takes no focus, keys or edits. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>
    /// Asked before each edit its user makes, with the text it would leave: typed (<see cref="ChangeReason.InputChange"/>),
    /// pasted (<see cref="ChangeReason.InputPaste"/>) or anything that empties it (<see cref="ChangeReason.InputClear"/>).
    /// Cancel to refuse the edit: the text, caret and selection stay. Text set from code is not asked about.
    /// </summary>
    public ChangeHandler<string>? OnChange { get; init; }

    /// <summary>
    /// Make <paramref name="field"/>, a text field or text area made without a value of its own (<c>TextField()</c>), the
    /// input: it shows the input's value from now on, and its edits set it.
    /// </summary>
    public Node Root(Node field)
    {
        Control = field;
        field.Bind(() => _value.Value, static (n, s) => n.Text = s);
        if (OnChange is not null)
        {
            field.FilterEdits(Ask);
        }

        field.OnTextChange(Edited);
        if (Disabled is not null)
        {
            field.Disabled(Disabled);
        }

        return field;
    }

    bool Ask(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert, EditSource source)
    {
        var next = string.Concat(text[..start], insert, text[end..]);
        var details = new ChangeDetails(
            next.Length == 0 ? ChangeReason.InputClear : source == EditSource.Paste ? ChangeReason.InputPaste : ChangeReason.InputChange,
            source == EditSource.Assistive ? null : PointerKind.Keyboard);
        OnChange!(next, ref details);
        if (details.IsCanceled)
        {
            return false;
        }

        _accepted = next;
        return true;
    }

    void Edited(ReadOnlySpan<char> text)
    {
        var accepted = _accepted;
        _accepted = null;
        if (text.SequenceEqual(_value.Peek()))
        {
            return;
        }

        _value.Set(accepted is not null && text.SequenceEqual(accepted) ? accepted : text.ToString());
    }
}
