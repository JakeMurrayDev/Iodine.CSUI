using System.Buffers;
using System.Text;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies which characters a one-time-code field takes; whitespace is dropped whatever the kind.</summary>
public enum OtpValidation : byte
{
    /// <summary>Specifies the digits 0 to 9.</summary>
    Numeric,

    /// <summary>Specifies the letters a to z and A to Z.</summary>
    Alpha,

    /// <summary>Specifies the digits 0 to 9 and the letters a to z and A to Z.</summary>
    Alphanumeric,

    /// <summary>Specifies any character; only <see cref="OtpField.Normalize"/> filters.</summary>
    None,
}

/// <summary>
/// A one-time-code field: a row of single-character slots that hold one value.
/// <code>
/// var code = new OtpField(6) { OnComplete = (v, in d) => Verify(v) };
/// code.Root(Div().FlexRow().Gap(8).Children(
///     code.Input(TextField().W(40)), code.Input(TextField().W(40)), code.Input(TextField().W(40)),
///     Separator.Root(Div().W(8).H(2)),
///     code.Input(TextField().W(40)), code.Input(TextField().W(40)), code.Input(TextField().W(40))));
/// </code>
/// </summary>
/// <remarks>
/// <para>Typing fills a slot and moves to the next; typing the character a slot already holds moves on without a
/// change. A pasted code fills the slots from the one pasted into. Backspace empties the slot, or the one before an
/// empty slot, and steps back; Delete empties the slot and stays; Ctrl+Backspace (Cmd on a Mac) clears the code. The
/// arrow keys move between slots (mirrored right to left), Home and Up go to the first, End and Down to the last filled
/// one. The field is one Tab stop: Tab enters at the first empty slot and leaves from any.</para>
/// <para>Each slot is a text field (<c>TextField()</c>), so an input method's text, assistive technology setting a
/// slot's value and the clipboard work as in any field. Slots made with <c>SecureField()</c> mask the code: each shows
/// the platform's mask character, refuses copy and cut, and is a password field to assistive technology. The field refuses every edit a slot would make to itself and
/// makes its own change to the code instead: every character entered (typed, composed, pasted, or set by a screen
/// reader) loses its whitespace, is kept only if <see cref="Validation"/> takes it, goes through
/// <see cref="Normalize"/>, and is cut to <see cref="Length"/> characters.</para>
/// <para>A slot holds a character (a Unicode scalar), not a UTF-16 unit, so a character outside the Basic Multilingual
/// Plane fills one slot.</para>
/// </remarks>
public sealed class OtpField
{
    const NodeStates RootStates = NodeStates.Complete | NodeStates.Filled;
    const NodeStates SlotStates = RootStates | NodeStates.ReadOnly | NodeStates.Required;

    readonly Signal<string> _value;
    readonly Signal<int> _last = Signal(0);
    readonly Signal<bool> _focused = Signal(false);
    readonly List<Node> _slots = new();
    Form? _form;
    Node _root, _label;
    string? _rawSeen;
    string _shownSeen = "";

    /// <summary>Initializes a new instance of the <see cref="OtpField"/> class.</summary>
    /// <param name="length">The number of slots: how many characters a code has.</param>
    /// <param name="defaultValue">The code the field starts with.</param>
    /// <remarks>The field keeps its own value.</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is less than 1.</exception>
    public OtpField(int length, string defaultValue = "") : this(length, Signal(defaultValue)) { }

    /// <summary>Initializes a new instance of the <see cref="OtpField"/> class.</summary>
    /// <param name="length">The number of slots: how many characters a code has.</param>
    /// <param name="value">The signal holding the field's value: the field shows its text, normalized, and sets it on each edit.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is less than 1.</exception>
    public OtpField(int length, Signal<string> value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        Length = length;
        _value = value;
        Direction = ReadingDirection.Value;
    }

    /// <summary>Gets how many characters a code has: the number of slots.</summary>
    /// <value>The number of slots.</value>
    public int Length { get; }

    /// <summary>Gets the code, read as a signal: the value normalized, at most <see cref="Length"/> characters.</summary>
    /// <value>The code.</value>
    public string Value => Shown(_value.Value);

    /// <summary>Gets a value indicating whether every slot holds a character, read as a signal.</summary>
    /// <value><see langword="true"/> if every slot holds a character; otherwise, <see langword="false"/>.</value>
    public bool IsComplete => Runes(Value) == Length;

    /// <summary>Gets or initializes which characters the field takes.</summary>
    /// <value>The kind of characters. The default is <see cref="OtpValidation.Numeric"/>.</value>
    public OtpValidation Validation { get; init; }

    /// <summary>Gets or initializes a function that has the last say over what is entered: to make letters upper case, say.</summary>
    /// <value>The function, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// It is given the text after whitespace and the characters <see cref="Validation"/> refuses are dropped. What it
    /// returns is filtered by <see cref="Validation"/> again and cut to <see cref="Length"/>. It makes strings; the
    /// built-in filtering makes none.
    /// </remarks>
    public Func<string, string>? Normalize { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the field is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the field is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A disabled field's slots take no focus, keys or edits.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the code can't be changed.</summary>
    /// <value>A function returning <see langword="true"/> while the code is read-only, or <see langword="null"/> if it never is.</value>
    /// <remarks>
    /// The slots of a read-only field are read-only text fields: they still take focus, and the arrow keys still move;
    /// no input method opens, Backspace and Delete change nothing and go on to the nodes around, and assistive technology
    /// hears that the code can't be changed.
    /// </remarks>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether a code must be entered.</summary>
    /// <value>A function returning <see langword="true"/> while a code is required, or <see langword="null"/> if it never is.</value>
    /// <remarks>A required field holds the <see cref="NodeStates.Required"/> state, for styles.</remarks>
    public Func<bool>? Required { get; init; }

    /// <summary>Gets or initializes which way the layout reads; Left and Right swap when it reads right to left.</summary>
    /// <value>The direction. The default is <see cref="UI.ReadingDirection"/> where the field is made.</value>
    public TextDirection Direction { get; init; }

    /// <summary>Gets or initializes the handler asked before each change the user makes, with the code it would leave.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// The details say whether the code was typed (<see cref="ChangeReason.InputChange"/>), pasted
    /// (<see cref="ChangeReason.InputPaste"/>), had a slot emptied by cutting it or by assistive technology
    /// (<see cref="ChangeReason.InputClear"/>), or changed by Backspace and Delete (<see cref="ChangeReason.Keyboard"/>).
    /// Canceling them refuses the change: the code and focus stay. A change that leaves the code as it is isn't asked
    /// about.
    /// </remarks>
    public ChangeHandler<string>? OnChange { get; init; }

    /// <summary>
    /// Gets or initializes the handler told when what was entered had characters dropped (other than whitespace), before
    /// the change.
    /// </summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// It is given the text as entered, and <see cref="ChangeReason.InputChange"/> or
    /// <see cref="ChangeReason.InputPaste"/>. The span is valid only during the call.
    /// </remarks>
    public CommitHandler<ReadOnlySpan<char>>? OnInvalid { get; init; }

    /// <summary>
    /// Gets or initializes the handler told when typing or pasting fills the last empty slot, or a paste replaces a full
    /// code with another, after the change.
    /// </summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>It is given the code, and <see cref="ChangeReason.InputChange"/> or <see cref="ChangeReason.InputPaste"/>.</remarks>
    public CommitHandler<string>? OnComplete { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the field submits the form it is built in when
    /// <see cref="OnComplete"/> is told of a code.
    /// </summary>
    /// <value><see langword="true"/> to submit the form; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    /// <remarks>
    /// The form is <see cref="Form.Current"/> where <see cref="Root"/> or the first <see cref="Input"/> is built, submitted
    /// with <see cref="Form.RequestSubmit"/> after <see cref="OnComplete"/> runs. Outside a form it does nothing.
    /// </remarks>
    public bool AutoSubmit { get; init; }

    /// <summary>Gets the slots made so far, in the order <see cref="Input"/> made them.</summary>
    /// <value>The slots.</value>
    public IReadOnlyList<Node> Slots => _slots;

    /// <summary>Makes a node the field: the group holding the slots.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The node holds the <see cref="NodeStates.Complete"/>, <see cref="NodeStates.Filled"/>,
    /// <see cref="NodeStates.ReadOnly"/> and <see cref="NodeStates.Required"/> states for its styles (and
    /// <see cref="NodeStates.FocusWithin"/> while a slot has focus).
    /// </remarks>
    public Node Root(Node node)
    {
        _root = node;
        _form ??= Form.Current;
        node.Role(Role.Group).State(RootStates | Parts.Given(ReadOnly, Required), () => States(Value));
        if (Disabled is not null)
        {
            node.Disabled(Disabled);
        }

        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        return node;
    }

    /// <summary>Makes a node the field's label: its text names the group and each slot.</summary>
    /// <param name="node">The label.</param>
    /// <returns>The node.</returns>
    public Node Label(Node node)
    {
        _label = node;
        if (_root.IsAlive)
        {
            _root.LabelledBy(node);
        }

        foreach (var slot in _slots)
        {
            if (slot.IsAlive)
            {
                slot.LabelledBy(node);
            }
        }

        return node;
    }

    /// <summary>Makes a text field the next slot: it shows its character of the code.</summary>
    /// <param name="field">
    /// The text field, made without a value of its own: <c>TextField()</c>, or <c>SecureField()</c> to mask the code.
    /// </param>
    /// <returns>The field.</returns>
    /// <remarks>
    /// Slots are numbered in the order they are made, whatever wraps them. A slot holds the field's states, and
    /// <see cref="NodeStates.Filled"/> while it holds a character. Tab, a press or <see cref="Node.Focus"/> on a slot
    /// past the first empty one lands on that one instead, and a slot taking focus selects its character, so the next
    /// key typed replaces it. On a phone the system offers the code from a message, which fills every slot.
    /// </remarks>
    public Node Input(Node field)
    {
        int i = _slots.Count;
        _slots.Add(field);
        _form ??= Form.Current;
        field.Bind(() => RuneAt(Value, i), static (n, rune) =>
        {
            Span<char> chars = stackalloc char[2];
            n.SetText(rune < 0 ? default : chars[..new Rune(rune).EncodeToUtf16(chars)]);
            if (n.IsFocused)
            {
                n.Select(0, int.MaxValue);
            }
        });
        field.State(SlotStates, () =>
        {
            var value = Value;
            var states = States(value);
            return RuneAt(value, i) < 0 ? states & ~NodeStates.Filled : states | NodeStates.Filled;
        });
        field.Bind(() => ActiveSlot() == i, static (n, active) => n.TabStop(active));
        field.Traits(TextContent.OneTimeCode, Validation == OtpValidation.Numeric ? TextKeyboard.Digits : TextKeyboard.Ascii);
        field.FilterEdits((text, start, end, insert, source) => Edit(i, text, start, end, insert, source));
        field.PassKeys(static (in KeyDownEvent k, int _, int _, int _) =>
            k.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.Backspace or Key.Delete);
        field.OnKeyDown(k => KeyDown(i, k));
        field.OnFocus(focused => Focused(i, focused));
        field.OnMouseDown(e => { if (e.Button == MouseButton.Left && !Pointers.Taps(e.Pointer)) { FocusSlot(i); } });
        field.OnMouseUp(e =>
        {
            if (Pointers.Taps(e.Pointer) && !e.IsCanceled && field.WindowBounds().Box.Contains(e.Position))
            {
                FocusSlot(i);
            }
        });
        if (Disabled is not null)
        {
            field.Disabled(Disabled);
        }

        if (ReadOnly is not null)
        {
            field.ReadOnly(ReadOnly);
        }

        if (_label.IsAlive)
        {
            field.LabelledBy(_label);
        }

        return field;
    }

    NodeStates States(string value) =>
        (Runes(value) == Length ? NodeStates.Complete : 0) | (value.Length > 0 ? NodeStates.Filled : 0)
        | Parts.Flags(ReadOnly, Required);

    bool IsReadOnly => ReadOnly is { } r && r();

    int ActiveSlot() => _focused.Value ? Math.Min(_last.Value, Length - 1) : Math.Min(Runes(Value), Length - 1);

    int EndSlot(string value) => Math.Min(Runes(value), Length - 1);

    string Peek() => Shown(_value.Peek());

    string Shown(string raw)
    {
        if (ReferenceEquals(raw, _rawSeen))
        {
            return _shownSeen;
        }

        string shown = raw;
        Span<char> into = stackalloc char[Length * 2];
        int n = Normalized(raw, into, out bool _);
        if (!into[..n].SequenceEqual(raw))
        {
            shown = into[..n].ToString();
        }

        (_rawSeen, _shownSeen) = (raw, shown);
        return shown;
    }

    void FocusSlot(int k)
    {
        if (_slots.Count == 0)
        {
            return;
        }

        k = Math.Clamp(Math.Min(k, EndSlot(Peek())), 0, _slots.Count - 1);
        var slot = _slots[k];
        if (!slot.IsAlive)
        {
            return;
        }

        slot.Focus();
        slot.Select(0, int.MaxValue);
    }

    void Focused(int i, bool focused)
    {
        if (!focused)
        {
            _focused.Set(false);
            return;
        }
        if (i > Runes(Peek()))
        {
            FocusSlot(i);
            return;
        }
        _last.Set(i);
        _focused.Set(true);
        _slots[i].Select(0, int.MaxValue);
    }

    bool KeyDown(int i, KeyDownEvent k)
    {
        bool boundary = (k.Modifiers & (Modifiers.Control | Modifiers.Super)) != 0 && (k.Modifiers & Modifiers.Alt) == 0;
        int last = Length - 1;
        switch (k.Key)
        {
            case Key.Left or Key.Right:
                bool back = (k.Key == Key.Left) != (Direction == TextDirection.RightToLeft);
                FocusSlot(boundary ? (back ? 0 : EndSlot(Peek())) : back ? Math.Max(0, i - 1) : Math.Min(last, i + 1));
                return true;
            case Key.Home or Key.Up:
                FocusSlot(0);
                return true;
            case Key.End or Key.Down:
                FocusSlot(EndSlot(Peek()));
                return true;
        }
        if (IsReadOnly)
        {
            return false;
        }

        var value = Peek();
        Span<char> next = stackalloc char[Length * 2];
        if (k.Key == Key.Backspace && boundary)
        {
            if (Request(default, ChangeReason.Keyboard, PointerKind.Keyboard, k.Modifiers))
            {
                FocusSlot(0);
            }
        }
        else if (k.Key == Key.Delete)
        {
            if (Request(next[..Remove(value, i, next)], ChangeReason.Keyboard, PointerKind.Keyboard, k.Modifiers))
            {
                FocusSlot(i);
            }
        }
        else if (k.Key == Key.Backspace)
        {
            int target = Math.Max(0, i - 1);
            int erase = RuneAt(value, i) < 0 ? target : i;
            if (Request(next[..Remove(value, erase, next)], ChangeReason.Keyboard, PointerKind.Keyboard, k.Modifiers))
            {
                FocusSlot(target);
            }
        }
        else
        {
            return false;
        }

        return true;
    }

    bool Edit(int i, ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert, EditSource source)
    {
        if (source is EditSource.Undo or EditSource.Redo || IsReadOnly)
        {
            return false;
        }
        if (source == EditSource.Composition && insert.IsEmpty)
        {
            return false;
        }
        if (source == EditSource.Typing && start == 0 && end == text.Length && text.Length > 0 && insert.SequenceEqual(text))
        {
            if (i < Length - 1)
            {
                FocusSlot(i + 1);
            }

            return false;
        }
        int rawLength = source == EditSource.Paste ? insert.Length : text.Length - (end - start) + insert.Length;
        char[]? rented = rawLength > 256 ? ArrayPool<char>.Shared.Rent(rawLength) : null;
        Span<char> raw = rented is not null ? rented : stackalloc char[256];
        raw = raw[..rawLength];
        if (source == EditSource.Paste)
        {
            insert.CopyTo(raw);
        }
        else
        {
            text[..start].CopyTo(raw);
            insert.CopyTo(raw[start..]);
            text[end..].CopyTo(raw[(start + insert.Length)..]);
        }
        try
        {
            var reason = source == EditSource.Paste ? ChangeReason.InputPaste : ChangeReason.InputChange;
            var pointer = source == EditSource.Assistive ? (PointerKind?)null : PointerKind.Keyboard;
            Span<char> entered = stackalloc char[Length * 2];
            int count = Normalized(raw, entered, out bool rejected);
            if (rejected)
            {
                OnInvalid?.Invoke(raw, new ChangeDetails(reason, pointer));
            }

            var value = Peek();
            Span<char> next = stackalloc char[Length * 2];
            if (count == 0)
            {
                if (raw.IsEmpty && source != EditSource.Paste)
                {
                    Request(next[..Remove(value, i, next)], ChangeReason.InputClear, pointer, Modifiers.None);
                }

                return false;
            }
            entered = entered[..count];
            if (Request(next[..Replace(value, i, entered, next)], reason, pointer, Modifiers.None))
            {
                FocusSlot(Math.Min(i + Runes(entered), Length - 1));
            }

            return false;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    bool Request(ReadOnlySpan<char> next, ChangeReason reason, PointerKind? pointer, Modifiers modifiers)
    {
        var value = Peek();
        if (next.SequenceEqual(value))
        {
            return false;
        }

        string code = next.ToString();
        var details = new ChangeDetails(reason, pointer, modifiers);
        if (OnChange is { } changed)
        {
            changed(code, ref details);
            if (details.IsCanceled)
            {
                return false;
            }
        }
        bool wasComplete = Runes(value) == Length;
        _value.Set(code);
        if (reason is ChangeReason.InputChange or ChangeReason.InputPaste
            && Runes(code) == Length && (!wasComplete || reason == ChangeReason.InputPaste))
        {
            OnComplete?.Invoke(code, new ChangeDetails(reason, pointer, modifiers));
            if (AutoSubmit)
            {
                _form?.RequestSubmit();
            }
        }

        return true;
    }

    int Normalized(ReadOnlySpan<char> text, Span<char> into, out bool rejected)
    {
        if (Normalize is not { } custom)
        {
            return Filter(text, Validation, stripSpace: true, into, Length, out rejected);
        }

        char[] all = ArrayPool<char>.Shared.Rent(Math.Max(1, text.Length));
        int n = Filter(text, Validation, stripSpace: true, all, int.MaxValue, out bool refused);
        string mine = custom(new string(all, 0, n));
        ArrayPool<char>.Shared.Return(all);
        int kept = Filter(mine, Validation, stripSpace: false, into, Length, out bool cut);
        rejected = refused || n > mine.Length || cut;
        return kept;
    }

    static int Filter(ReadOnlySpan<char> text, OtpValidation kind, bool stripSpace, Span<char> into, int max, out bool rejected)
    {
        rejected = false;
        int written = 0, kept = 0;
        for (int i = 0; i < text.Length;)
        {
            Rune.DecodeFromUtf16(text[i..], out var rune, out int used);
            var unit = text.Slice(i, used);
            i += used;
            if (stripSpace && (Rune.IsWhiteSpace(rune) || rune.Value == 0xFEFF))
            {
                continue;
            }

            if (!Takes(kind, rune) || kept == max)
            {
                rejected = true;
                continue;
            }
            unit.CopyTo(into[written..]);
            written += used;
            kept++;
        }
        return written;
    }

    static bool Takes(OtpValidation kind, Rune r) => kind switch
    {
        OtpValidation.Numeric => r.Value is >= '0' and <= '9',
        OtpValidation.Alpha => r.Value is >= 'a' and <= 'z' or >= 'A' and <= 'Z',
        OtpValidation.Alphanumeric => r.Value is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z',
        _ => true,
    };

    int Replace(string value, int i, ReadOnlySpan<char> entered, Span<char> into)
    {
        int from = UnitOf(value, i), to = UnitOf(value, i + Runes(entered));
        Span<char> joined = stackalloc char[from + entered.Length + (value.Length - to)];
        value.AsSpan(0, from).CopyTo(joined);
        entered.CopyTo(joined[from..]);
        value.AsSpan(to).CopyTo(joined[(from + entered.Length)..]);
        return Normalize is null ? Cut(joined, into, Length) : Normalized(joined, into, out _);
    }

    static int Remove(string value, int i, Span<char> into)
    {
        int from = UnitOf(value, i);
        if (from == value.Length)
        {
            value.AsSpan().CopyTo(into);
            return value.Length;
        }
        int to = UnitOf(value, i + 1);
        value.AsSpan(0, from).CopyTo(into);
        value.AsSpan(to).CopyTo(into[from..]);
        return value.Length - (to - from);
    }

    static int Cut(ReadOnlySpan<char> text, Span<char> into, int runes)
    {
        int end = UnitOf(text, runes);
        text[..end].CopyTo(into);
        return end;
    }

    static int Runes(ReadOnlySpan<char> text)
    {
        int n = 0;
        for (int i = 0; i < text.Length; n++)
        {
            i += char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
        }

        return n;
    }

    static int UnitOf(ReadOnlySpan<char> text, int rune)
    {
        int i = 0;
        for (int n = 0; n < rune && i < text.Length; n++)
        {
            i += char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
        }

        return i;
    }

    static int RuneAt(string value, int i)
    {
        int at = UnitOf(value, i);
        if (at >= value.Length)
        {
            return -1;
        }

        Rune.DecodeFromUtf16(value.AsSpan(at), out var rune, out _);
        return rune.Value;
    }
}
