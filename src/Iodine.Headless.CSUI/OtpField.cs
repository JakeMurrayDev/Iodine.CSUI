using System.Buffers;
using System.Text;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Which characters a one-time-code field takes; whitespace is dropped whatever the kind.</summary>
public enum OtpValidation : byte
{
    /// <summary>The digits 0 to 9.</summary>
    Numeric,
    /// <summary>The letters a to z and A to Z.</summary>
    Alpha,
    /// <summary>Digits and letters, as above.</summary>
    Alphanumeric,
    /// <summary>Any character; only <see cref="OtpField.Normalize"/> filters.</summary>
    None,
}

/// <summary>
/// A one-time-code field: a row of single-character slots that hold one value. Typing fills a slot and moves to the
/// next, a pasted code fills the slots from the one pasted into, Backspace walks back, and the arrow keys move between
/// slots. The field is one Tab stop: Tab enters at the first empty slot and leaves from any.
/// <para>Each slot is a text field (<c>TextField()</c>), so an input method's text, assistive technology setting a
/// slot's value and the clipboard work as in any field. The field refuses every edit a slot would make to itself and
/// makes its own change to the code instead: every character entered (typed, composed, pasted, or set by a screen
/// reader) loses its whitespace, is kept only if <see cref="Validation"/> takes it, goes through
/// <see cref="Normalize"/>, and is cut to <see cref="Length"/> characters.</para>
/// <code>
/// var code = new OtpField(6) { OnComplete = (v, in d) => Verify(v) };
/// code.Root(Div().FlexRow().Gap(8).Children(
///     code.Input(TextField().W(40)), code.Input(TextField().W(40)), code.Input(TextField().W(40)),
///     Separator.Root(Div().W(8).H(2)),
///     code.Input(TextField().W(40)), code.Input(TextField().W(40)), code.Input(TextField().W(40))));
/// </code>
/// </summary>
public sealed class OtpField
{
    const NodeStates RootStates = NodeStates.Complete | NodeStates.Filled | NodeStates.ReadOnly | NodeStates.Required;
    const NodeStates SlotStates = RootStates;

    readonly Signal<string> _value;
    readonly Signal<int> _last = Signal(0);        // the slot that last took focus
    readonly Signal<bool> _focused = Signal(false); // a slot has focus
    readonly List<Node> _slots = new();
    Node _root, _label;
    // The value as last normalized, for the string it was made from: a value set from code is normalized once.
    string? _rawSeen;
    string _shownSeen = "";

    /// <summary>A field of <paramref name="length"/> slots that keeps its own value, starting at <paramref name="defaultValue"/>.</summary>
    public OtpField(int length, string defaultValue = "") : this(length, Signal(defaultValue)) { }

    /// <summary>
    /// A field of <paramref name="length"/> slots whose value is <paramref name="value"/>: it shows that signal's text,
    /// normalized, and sets it on each edit.
    /// </summary>
    public OtpField(int length, Signal<string> value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        Length = length;
        _value = value;
        Direction = ReadingDirection.Value;
    }

    /// <summary>How many characters a code has: the number of slots.</summary>
    public int Length { get; }

    /// <summary>The code: the value normalized, at most <see cref="Length"/> characters. Read as a signal.</summary>
    public string Value => Shown(_value.Value);

    /// <summary>Whether every slot holds a character. Read as a signal.</summary>
    public bool IsComplete => Runes(Value) == Length;

    /// <summary>Which characters it takes (digits by default).</summary>
    public OtpValidation Validation { get; init; }

    /// <summary>
    /// A last say over what is entered, after whitespace and the characters <see cref="Validation"/> refuses are dropped:
    /// to make letters upper case, say. What it returns is filtered by <see cref="Validation"/> again and cut to
    /// <see cref="Length"/>. It makes strings; the built-in filtering makes none.
    /// </summary>
    public Func<string, string>? Normalize { get; init; }

    /// <summary>Whether it is disabled: its slots take no focus, keys or edits. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Whether the code can't be changed: the slots still take focus, and the arrow keys still move. Read as a signal.</summary>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Whether a code must be entered: the Required state, for styles. Read as a signal.</summary>
    public Func<bool>? Required { get; init; }

    /// <summary>Which way the layout reads; Left and Right swap when right to left. Read from <see cref="UI.ReadingDirection"/> where the field is made.</summary>
    public TextDirection Direction { get; init; }

    /// <summary>
    /// Asked before each change its user makes, with the code it would leave: typed
    /// (<see cref="ChangeReason.InputChange"/>), pasted (<see cref="ChangeReason.InputPaste"/>), a slot emptied by
    /// cutting it or by assistive technology (<see cref="ChangeReason.InputClear"/>), or Backspace and Delete
    /// (<see cref="ChangeReason.Keyboard"/>). Cancel to refuse it: the code and focus stay. A change that leaves the code
    /// as it is isn't asked about.
    /// </summary>
    public ChangeHandler<string>? OnChange { get; init; }

    /// <summary>
    /// Told when what was entered had characters dropped (other than whitespace), before the change: with the text as
    /// entered, and <see cref="ChangeReason.InputChange"/> or <see cref="ChangeReason.InputPaste"/>. The span is valid
    /// only during the call.
    /// </summary>
    public CommitHandler<ReadOnlySpan<char>>? OnInvalid { get; init; }

    /// <summary>
    /// Told when typing or pasting fills the last empty slot, or a paste replaces a full code with another, after the
    /// change: with the code, and <see cref="ChangeReason.InputChange"/> or <see cref="ChangeReason.InputPaste"/>.
    /// </summary>
    public CommitHandler<string>? OnComplete { get; init; }

    /// <summary>The slots made so far, in the order <see cref="Input"/> made them.</summary>
    public IReadOnlyList<Node> Slots => _slots;

    /// <summary>
    /// Make <paramref name="node"/> the field: the group holding the slots, with the Complete, Filled, ReadOnly and
    /// Required states for its styles (and FocusWithin while a slot has focus).
    /// </summary>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.Group).State(RootStates, () => States(Value));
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

    /// <summary>Make <paramref name="node"/> the field's label: its text names the group and each slot.</summary>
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

    /// <summary>
    /// Make <paramref name="field"/>, a text field made without a value of its own (<c>TextField()</c>), the next slot:
    /// slots are numbered in the order they are made, whatever wraps them. It shows its character of the code, with the
    /// field's states and Filled while it holds one.
    /// </summary>
    public Node Input(Node field)
    {
        int i = _slots.Count;
        _slots.Add(field);
        field.Bind(() => RuneAt(Value, i), static (n, rune) =>
        {
            Span<char> chars = stackalloc char[2];
            n.SetText(rune < 0 ? default : chars[..new Rune(rune).EncodeToUtf16(chars)]);
            if (n.IsFocused)
            {
                n.Select(0, int.MaxValue);   // the next key typed replaces it
            }
        });
        field.State(SlotStates, () =>
        {
            var value = Value;
            var states = States(value);
            return RuneAt(value, i) < 0 ? states & ~NodeStates.Filled : states | NodeStates.Filled;
        });
        field.Bind(() => ActiveSlot() == i, static (n, active) => n.TabStop(active));
        field.FilterEdits((text, start, end, insert, source) => Edit(i, text, start, end, insert, source));
        field.PassKeys(static (in KeyDownEvent k, int _, int _, int _) =>
            k.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.Backspace or Key.Delete);
        field.OnKeyDown(k => KeyDown(i, k));
        field.OnFocus(focused => Focused(i, focused));
        field.OnMouseDown(e => { if (e.Button == MouseButton.Left) { FocusSlot(i); } });
        if (Disabled is not null)
        {
            field.Disabled(Disabled);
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

    // The slot Tab stops at: the one with focus while a slot has it, else the first empty one (the last when full).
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

    // ---------------------------------------------------------------------------------- focus

    // Focus slot k and select its character, so the next key typed replaces it. A slot past the first empty one gives
    // way to it: the code fills from the start.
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
            _focused.Set(false);   // a slot taking focus next sets it again, in the same batch
            return;
        }
        if (i > Runes(Peek()))
        {
            FocusSlot(i);   // Tab, a press or Focus() on a slot past the first empty one: to that one instead
            return;
        }
        _last.Set(i);
        _focused.Set(true);
        _slots[i].Select(0, int.MaxValue);
    }

    // ---------------------------------------------------------------------------------- keys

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
            return false;   // Backspace and Delete change nothing, and go on to the nodes around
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
            // From a filled slot, its own character; from an empty one, the one before.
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

    // ---------------------------------------------------------------------------------- edits

    bool Edit(int i, ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert, EditSource source)
    {
        if (source is EditSource.Undo or EditSource.Redo || IsReadOnly)
        {
            return false;
        }
        // An input method beginning over the selected character: the slot keeps it, and the result comes as typing.
        if (source == EditSource.Composition && insert.IsEmpty)
        {
            return false;
        }
        // The same character typed over itself: nothing changes, and focus moves on.
        if (source == EditSource.Typing && start == 0 && end == text.Length && text.Length > 0 && insert.SequenceEqual(text))
        {
            if (i < Length - 1)
            {
                FocusSlot(i + 1);
            }

            return false;
        }
        // What was entered: a paste is the clipboard's text; anything else, the text the slot would hold.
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
                // Emptied (erased, cut, or cleared by assistive technology): the slot's character goes. Text whose every
                // character was refused, or an empty clipboard, changes nothing; the slot keeps its character, selected.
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

    // Ask for the code to become next; set it unless refused. True when it changed.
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
        if (OnComplete is { } complete && reason is ChangeReason.InputChange or ChangeReason.InputPaste
            && Runes(code) == Length && (!wasComplete || reason == ChangeReason.InputPaste))
        {
            complete(code, new ChangeDetails(reason, pointer, modifiers));
        }

        return true;
    }

    // ---------------------------------------------------------------------------------- the code's text

    // Normalize text into `into` (room for Length characters of two UTF-16 units each): drop whitespace, keep the
    // characters the validation takes, run Normalize, filter again and cut to Length. rejected: a character other than
    // whitespace was dropped, or there were too many.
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

    // The code with `entered` written over it from slot i, the characters after kept, cut to Length. A custom
    // normalization sees the whole result.
    int Replace(string value, int i, ReadOnlySpan<char> entered, Span<char> into)
    {
        int from = UnitOf(value, i), to = UnitOf(value, i + Runes(entered));
        Span<char> joined = stackalloc char[from + entered.Length + (value.Length - to)];
        value.AsSpan(0, from).CopyTo(joined);
        entered.CopyTo(joined[from..]);
        value.AsSpan(to).CopyTo(joined[(from + entered.Length)..]);
        return Normalize is null ? Cut(joined, into, Length) : Normalized(joined, into, out _);
    }

    // The code without its character in slot i (the code as it is when there is none).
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

    // Slots hold characters (Unicode scalars), so a character outside the Basic Multilingual Plane fills one slot.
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

    // The character in slot i, or -1 when the slot is empty.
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
