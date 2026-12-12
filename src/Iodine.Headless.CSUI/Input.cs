using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A text input: a text field (or text area) whose value is a string signal, asked before each edit its user makes.
/// <code>
/// var name = new Input { OnChange = (v, ref d) => { if (v.Length > 20) d.Cancel(); } };
/// name.Root(TextField(placeholder: "Name"));
/// </code>
/// </summary>
/// <remarks>
/// The field itself does the editing (caret, selection, clipboard, undo, input methods). The input keeps the value,
/// tells <see cref="OnChange"/> each edit's cause, which can refuse it, and carries the field's disabled state.
/// </remarks>
public sealed class Input
{
    readonly Signal<string> _value;
    string? _accepted;

    /// <summary>Initializes a new instance of the <see cref="Input"/> class.</summary>
    /// <param name="defaultValue">The text the input starts with.</param>
    /// <remarks>The input keeps its own value.</remarks>
    public Input(string defaultValue = "") : this(Signal(defaultValue)) { }

    /// <summary>Initializes a new instance of the <see cref="Input"/> class.</summary>
    /// <param name="value">The signal holding the input's value: the field shows its text and sets it on each edit.</param>
    public Input(Signal<string> value) => _value = value;

    /// <summary>Gets the input's text, read as a signal.</summary>
    /// <value>The text.</value>
    public string Value => _value.Value;

    /// <summary>Gets the field the input was made from.</summary>
    /// <value>The field, or <c>default</c> until <see cref="Root"/> is called.</value>
    public Node Control { get; private set; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the input is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the input is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A disabled input takes no focus, keys or edits.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes the handler asked before each edit the user makes, with the text it would leave.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// The details say whether the text was typed (<see cref="ChangeReason.InputChange"/>), pasted
    /// (<see cref="ChangeReason.InputPaste"/>) or emptied (<see cref="ChangeReason.InputClear"/>). Canceling them refuses
    /// the edit: the text, caret and selection stay. Text set from code is not asked about.
    /// </remarks>
    public ChangeHandler<string>? OnChange { get; init; }

    /// <summary>Makes a text field or text area the input: it shows the input's value from now on, and its edits set it.</summary>
    /// <param name="field">The field, made without a value of its own (<c>TextField()</c>).</param>
    /// <returns>The field.</returns>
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
