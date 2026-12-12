using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A field for a number: a text field that takes only what could be a number in its <see cref="Format"/>, with
/// buttons that step it up and down (held, they repeat), the arrow keys, optionally the wheel, and an area that
/// scrubs it as the pointer drags across. Its value is a <c>double?</c>, null when empty.
/// <para>Each change is asked of <see cref="OnChange"/> first, with its cause, and can be refused. <see cref="OnCommit"/>
/// hears the value an interaction settled on: when the field is left, after a key's or a click's step, and when a hold
/// or a scrub is let go; never while typing.</para>
/// <para>Typed text stays as typed while the field has focus (the value follows it when it reads as a number); leaving
/// the field, or a step, shows the value in the format again.</para>
/// <code>
/// var qty = new NumberField(1) { Min = 0, Max = 99 };
/// qty.Root(Div().FlexRow().Children(
///     qty.Decrement(Box(24).Child(Text("−"))),
///     qty.Input(TextField()),
///     qty.Increment(Box(24).Child(Text("+")))));
/// </code>
/// </summary>
public sealed class NumberField
{
    enum Outcome : byte { Unchanged, Applied, Canceled }

    // Integers past this lose their units in a double; with no bounds given, values stay within it.
    const double SafeInteger = 9007199254740991;
    static readonly TimeSpan HoldDelay = TimeSpan.FromMilliseconds(400), HoldPeriod = TimeSpan.FromMilliseconds(60),
        TouchSettle = TimeSpan.FromMilliseconds(50);

    readonly Signal<double?> _value;
    readonly Signal<bool> _scrubbing = Signal(false);
    Node _input;
    string _symbols = "";

    bool _textDirty;     // the field shows what was typed, not the value's format, until it is left or stepped
    bool _pending;       // a change applied and not yet committed
    double? _typed;      // what the typed text reads as
    bool _typedReads, _typedEmpty;
    double? _lastChanged;

    Ticker? _hold;
    bool _holding, _holdTicked, _pressed;
    int _holdDirection;
    Modifiers _holdModifiers;
    PointerKind _holdPointer;
    Node _holdButton;

    float _scrubbed;     // movement along the scrub area's axis since the last step
    Point _scrubAt;
    double _wheeled;     // trackpad movement since the last step

    /// <summary>A field that keeps its own value, starting at <paramref name="defaultValue"/> (null: empty).</summary>
    public NumberField(double? defaultValue = null) : this(Signal(defaultValue)) { }

    /// <summary>A field whose value is <paramref name="value"/>: it reads and sets that signal.</summary>
    public NumberField(Signal<double?> value) => _value = value;

    /// <summary>The value; null when the field is empty. Read as a signal.</summary>
    public double? Value => _value.Value;

    /// <summary>Whether the scrub area is being dragged. Read as a signal.</summary>
    public bool Scrubbing => _scrubbing.Value;

    /// <summary>The least value; steps and typing stop there. Null: no least value.</summary>
    public double? Min { get; init; }

    /// <summary>The greatest value. Null: no greatest value.</summary>
    public double? Max { get; init; }

    /// <summary>What a step adds or takes away: 1 unless set.</summary>
    public double Step { get; init; } = 1;

    /// <summary>The step with Alt (Option) held: 0.1 unless set.</summary>
    public double SmallStep { get; init; } = 0.1;

    /// <summary>The step with Shift held: 10 unless set.</summary>
    public double LargeStep { get; init; } = 10;

    /// <summary>
    /// Whether a step lands on a multiple of the step from <see cref="Min"/> (or 0): from 5.5, up goes to 6 and down to 5.
    /// Off unless set: a step adds the step to what is there.
    /// </summary>
    public bool SnapOnStep { get; init; }

    /// <summary>Whether a typed value may lie outside <see cref="Min"/> and <see cref="Max"/>; steps still stop there.</summary>
    public bool AllowOutOfRange { get; init; }

    /// <summary>Whether the wheel steps the value, while the field has focus and the pointer is over it. Off unless set.</summary>
    public bool AllowWheelScrub { get; init; }

    /// <summary>How the value is shown and typed: <see cref="NumberFormat.Decimal"/> unless set.</summary>
    public NumberFormat Format { get; init; } = NumberFormat.Decimal;

    /// <summary>Whether it is disabled: no focus, typing, steps or scrubbing. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Whether it is read-only: its text can be focused and selected, but nothing changes it. Read as a signal.</summary>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Whether a value must be given before its form is sent; said to assistive technology. Read as a signal.</summary>
    public Func<bool>? Required { get; init; }

    /// <summary>
    /// Asked before the value changes, with the value it would take (already clamped and rounded) and why: typed
    /// (<see cref="ChangeReason.InputChange"/>, <see cref="ChangeReason.InputPaste"/>, <see cref="ChangeReason.InputClear"/>),
    /// the field left (<see cref="ChangeReason.InputBlur"/>), a key, a stepper, the wheel or a scrub. A step's
    /// <see cref="ChangeDetails.Direction"/> says which way. Cancel to keep the value; refusing a typed change refuses the edit.
    /// </summary>
    public ChangeHandler<double?>? OnChange { get; init; }

    /// <summary>Told of the value an interaction settled on; see <see cref="NumberField"/>.</summary>
    public CommitHandler<double?>? OnCommit { get; init; }

    // ---------------------------------------------------------------- parts

    /// <summary>Make <paramref name="node"/> the field's root: it has the field's states, for its styles.</summary>
    public Node Root(Node node) => Mirror(node);

    /// <summary>Make <paramref name="node"/> the group holding the field's input and buttons.</summary>
    public Node Group(Node node) => Mirror(node.Role(Role.Group));

    /// <summary>
    /// Make <paramref name="field"/>, a text field made without a value of its own (<c>TextField()</c>), the input: it
    /// shows the value in the format, takes only what could be a number, and steps with the arrow keys (Home and End go
    /// to <see cref="Min"/> and <see cref="Max"/> when there are such). The only Tab stop of the field.
    /// </summary>
    public Node Input(Node field)
    {
        _input = field;
        _symbols = Format.TypableSymbols(negatives: Min is not { } min || min < 0 || AllowOutOfRange);
        field.Bind(() => _value.Value, (_, v) => { if (!_textDirty) { WriteText(v); } });
        field.FilterEdits(Accepts);
        field.OnTextChange(Typed);
        field.PassKeys((in KeyDownEvent k, int _, int _, int _) =>
            k.Key is Key.Up or Key.Down || (k.Key == Key.Home && Min is not null) || (k.Key == Key.End && Max is not null));
        field.OnKeyDown(KeyDown);
        field.OnFocus(focused => { if (!focused) { Left(); } });
        if (AllowWheelScrub)
        {
            field.OnWheel(Wheel);
        }

        if (Disabled is not null)
        {
            field.Disabled(Disabled);
        }

        return Mirror(field);
    }

    /// <summary>Make <paramref name="node"/> the button that steps up: pressed, it steps once; held, it repeats.</summary>
    public Node Increment(Node node) => Stepper(node, 1);

    /// <summary>Make <paramref name="node"/> the button that steps down: pressed, it steps once; held, it repeats.</summary>
    public Node Decrement(Node node) => Stepper(node, -1);

    /// <summary>
    /// Make <paramref name="node"/> an area that scrubs the value: dragging across it steps it by the step for each pixel
    /// moved, once the pointer has moved <paramref name="pixelSensitivity"/> pixels, right (or up) for more. It carries
    /// <see cref="NodeStates.Dragging"/> while it scrubs, and a label inside it may make it the field's handle.
    /// </summary>
    public Node ScrubArea(Node node, Orientation direction = Orientation.Horizontal, float pixelSensitivity = 2)
    {
        node.Role(Role.Generic);
        node.OnMouseDown(e => ScrubStart(e));
        node.OnMouseMove(m => ScrubMove(m, direction == Orientation.Vertical, pixelSensitivity));
        node.OnMouseUp(_ => ScrubEnd());
        node.State(NodeStates.Dragging, () => _scrubbing.Value);
        return Mirror(node);
    }

    // ---------------------------------------------------------------- from code

    /// <summary>Step up as a press of the increment button would, from code: <see cref="OnChange"/> is asked, and can cancel.</summary>
    public void Increase(Modifiers modifiers = Modifiers.None) => Click(1, modifiers, null);

    /// <summary>Step down as a press of the decrement button would, from code.</summary>
    public void Decrease(Modifiers modifiers = Modifiers.None) => Click(-1, modifiers, null);

    // ---------------------------------------------------------------- states

    Node Mirror(Node part)
    {
        if (ReadOnly is not null || Required is not null)
        {
            part.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        }

        if (Disabled is not null && part != _input)
        {
            part.Disabled(Disabled);
        }

        return part;
    }

    bool IsDisabled() => Disabled is { } d && d();

    // Typing, steps and scrubs all stop: disabled, or read-only.
    bool Inert()
    {
        using (UntrackScope())
        {
            return IsDisabled() || (ReadOnly is { } r && r());
        }
    }

    // ---------------------------------------------------------------- value

    Outcome Request(double? requested, ChangeReason reason, PointerKind? pointer, Modifiers modifiers = Modifiers.None,
        int direction = 0, bool typed = false, bool wasDirty = false)
    {
        double? current = _value.Peek();
        double? next = requested is { } r ? Validate(r, clamp: !(typed && AllowOutOfRange)) : null;
        // A typed value is said even when it comes to the value there, as 1000 typed into a field held at its maximum.
        if (next == current && !(typed && (requested != current || wasDirty)))
        {
            return Outcome.Unchanged;
        }

        if (OnChange is { } handler)
        {
            var details = new ChangeDetails(reason, pointer, modifiers, direction: direction);
            handler(next, ref details);
            if (details.IsCanceled)
            {
                return Outcome.Canceled;
            }
        }
        _pending = true;
        _lastChanged = next;
        _value.Set(next);
        return Outcome.Applied;
    }

    void Commit(ChangeReason reason, double? value, PointerKind? pointer)
    {
        _pending = false;
        if (OnCommit is not { } handler)
        {
            return;
        }

        var details = new ChangeDetails(reason, pointer);
        handler(value, in details);
    }

    double Validate(double value, bool clamp)
    {
        if (clamp)
        {
            value = Clamp(value);
        }

        value = Format.Rounds ? Round(value) : Clean(value);
        return clamp ? Clamp(value) : value;
    }

    double Clamp(double value) => Math.Clamp(value, Min ?? -SafeInteger, Math.Max(Min ?? -SafeInteger, Max ?? SafeInteger));

    // As the format shows it, read back: 1.234 in a format of two decimals is 1.23.
    double Round(double value)
    {
        Span<char> text = stackalloc char[64];
        return Format.TryFormat(value, text, out int n) && Format.TryParse(text[..n], out var shown) ? shown : value;
    }

    // Binary fractions made by adding (0.1 + 0.7) come back to the decimal they stand for (0.8); real precision stays.
    static double Clean(double value)
    {
        Span<char> text = stackalloc char[32];
        if (!double.IsFinite(value) || !value.TryFormat(text, out int n, "G15", System.Globalization.CultureInfo.InvariantCulture))
        {
            return value;
        }

        double near = double.Parse(text[..n], System.Globalization.CultureInfo.InvariantCulture);
        return Math.Abs(near - value) <= Math.Min(2.220446049250313e-16 * Math.Max(1, Math.Abs(value)), 1e-10) ? near : value;
    }

    double Amount(Modifiers modifiers) =>
        (modifiers & Modifiers.Alt) != 0 ? SmallStep : (modifiers & Modifiers.Shift) != 0 ? LargeStep : Step;

    // Up lands on the multiple at or below the sum, down on the one at or above, so a step from between two goes to the next.
    double Snap(double value, double amount, int direction)
    {
        double grid = Math.Abs(amount), from = Min ?? 0, slack = grid * 1e-10;
        double steps = direction > 0 ? Math.Floor((value - from + slack) / grid) : Math.Ceiling((value - from - slack) / grid);
        return from + steps * grid;
    }

    /// <summary>Step by <paramref name="direction"/> steps (a scrub's may be several), from the typed value if there is one.</summary>
    Outcome StepBy(double direction, Modifiers modifiers, ChangeReason reason, PointerKind? pointer)
    {
        double amount = Amount(modifiers);
        double? from = _textDirty && _typedReads ? _typed : _value.Peek();
        bool wasDirty = _textDirty;
        _textDirty = false;   // a step shows the value again
        Outcome outcome;
        if (from is not { } start)
        {
            outcome = Request(Clamp(0), reason, pointer, modifiers);
        }
        else
        {
            int sign = Math.Sign(direction);
            double next = start + direction * amount;
            if (SnapOnStep && amount != 0)
            {
                next = Snap(next, amount, sign);
            }

            outcome = Request(next, reason, pointer, modifiers, sign);
        }
        if (outcome == Outcome.Canceled)
        {
            _textDirty = wasDirty;
        }
        else if (outcome == Outcome.Unchanged && wasDirty)
        {
            WriteText(_value.Peek());
        }

        return outcome;
    }

    void WriteText(double? value)
    {
        if (!_input.IsAlive)
        {
            return;
        }

        if (value is not { } v) { _input.SetText(default); return; }
        Span<char> text = stackalloc char[64];
        if (Format.TryFormat(v, text, out int n))
        {
            _input.SetText(text[..n]);
        }
    }

    // ---------------------------------------------------------------- typing

    bool Accepts(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert, EditSource source)
    {
        if (Inert())
        {
            return false;
        }

        int length = text.Length - (end - start) + insert.Length;
        if (length > 128)
        {
            return false;
        }

        if (source is EditSource.Typing or EditSource.Composition && !Typable(text, start, end, insert))
        {
            return false;
        }

        Span<char> next = stackalloc char[length];
        text[..start].CopyTo(next);
        insert.CopyTo(next[start..]);
        text[end..].CopyTo(next[(start + insert.Length)..]);
        bool wasDirty = _textDirty;
        _textDirty = true;   // the field shows the user's text now: the value it sets does not rewrite it
        Outcome outcome;
        if (next.Trim().IsEmpty)
        {
            outcome = Request(null, ChangeReason.InputClear, PointerKind.Keyboard, typed: true, wasDirty: wasDirty);
        }
        else if (Format.TryParse(next, out var number))
        {
            outcome = Request(number, source == EditSource.Paste ? ChangeReason.InputPaste : ChangeReason.InputChange,
                source == EditSource.Assistive ? null : PointerKind.Keyboard, typed: true, wasDirty: wasDirty);
        }
        else if (source is EditSource.Paste or EditSource.Assistive)
        {
            outcome = Outcome.Canceled;   // pasted text that is no number
        }
        else
        {
            return true;   // a number on its way: "-", "1."
        }

        if (outcome != Outcome.Canceled)
        {
            return true;
        }

        _textDirty = wasDirty;
        return false;
    }

    // Typed characters must be digits or the format's symbols, and a sign, decimal point, percent or currency symbol
    // can't be typed twice, unless the one there is typed over.
    bool Typable(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert)
    {
        foreach (char c in insert)
        {
            if (NumberFormat.DigitOf(c) >= 0)
            {
                continue;
            }

            if (!_symbols.Contains(c))
            {
                return false;
            }

            int kind = Kind(c);
            if (kind == 0)
            {
                continue;
            }

            foreach (char k in text[..start])
            {
                if (Kind(k) == kind)
                {
                    return false;
                }
            }

            foreach (char k in text[end..])
            {
                if (Kind(k) == kind)
                {
                    return false;
                }
            }
        }
        return true;
    }

    // Which once-only symbol a character is: 1 a sign, 2 the decimal point, 3 a percent sign, 4 the currency symbol.
    int Kind(char c)
    {
        var info = Format.Info;
        if (c is '-' or '+' or '−' or '－' or '‒' or '–' or '—' or '﹣' or '＋' or '﹢')
        {
            return 1;
        }

        if (info.NumberDecimalSeparator is [var point] && c == point || c is '．' or '٫')
        {
            return 2;
        }

        if (c is '%' or '٪' or '％' or '﹪')
        {
            return 3;
        }

        if (Format.Style == NumberStyle.Currency && info.CurrencySymbol.Contains(c))
        {
            return 4;
        }

        return 0;
    }

    void Typed(ReadOnlySpan<char> text)
    {
        _typedEmpty = text.Trim().IsEmpty;
        _typedReads = Format.TryParse(text, out var number);
        _typed = _typedReads ? number : null;
    }

    bool KeyDown(KeyDownEvent k)
    {
        if (Inert())
        {
            return false;
        }

        switch (k.Key)
        {
            case Key.Up or Key.Down:
                if (StepBy(k.Key == Key.Up ? 1 : -1, k.Modifiers, ChangeReason.Keyboard, PointerKind.Keyboard) == Outcome.Applied)
                {
                    Commit(ChangeReason.Keyboard, _value.Peek(), PointerKind.Keyboard);
                }

                return true;
            case Key.Home when Min is { } min:
                ToEnd(min, k);
                return true;
            case Key.End when Max is { } max:
                ToEnd(max, k);
                return true;
        }
        return false;
    }

    void ToEnd(double end, in KeyDownEvent k)
    {
        bool wasDirty = _textDirty;
        _textDirty = false;
        var outcome = Request(end, ChangeReason.Keyboard, PointerKind.Keyboard, k.Modifiers);
        if (outcome == Outcome.Applied)
        {
            Commit(ChangeReason.Keyboard, _value.Peek(), PointerKind.Keyboard);
        }
        else if (outcome == Outcome.Canceled)
        {
            _textDirty = wasDirty;
        }
        else if (wasDirty)
        {
            WriteText(_value.Peek());
        }
    }

    // Leaving the field takes what was typed (rounded, if the format rounds), commits, and shows the value formatted.
    void Left()
    {
        if (Inert())
        {
            return;
        }

        bool edited = _textDirty;
        if (!edited && !_pending)
        {
            return;
        }

        double? current = _value.Peek();
        Outcome outcome;
        if (edited && _typedEmpty)
        {
            outcome = Request(null, ChangeReason.InputClear, null);
        }
        else if (edited && !_typedReads)
        {
            return;   // no number: the text stays, and nothing is said
        }
        else if (edited || Format.Rounds)
        {
            outcome = Request(edited ? _typed : current, ChangeReason.InputBlur, null);
        }
        else
        {
            outcome = Outcome.Unchanged;
        }

        if (outcome == Outcome.Canceled)
        {
            return;
        }

        _textDirty = false;
        if (edited || outcome == Outcome.Applied || _pending)
        {
            Commit(edited && _typedEmpty ? ChangeReason.InputClear : ChangeReason.InputBlur, _value.Peek(), null);
        }

        WriteText(_value.Peek());
    }

    // ---------------------------------------------------------------- wheel

    bool Wheel(ScrollWheelEvent e)
    {
        if (!_input.IsAlive || !_input.IsFocused || Inert() || (e.Modifiers & Modifiers.Control) != 0)
        {
            return false;
        }

        bool sideways = (e.Modifiers & Modifiers.Shift) != 0 && Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y);
        double delta = sideways ? e.Delta.X : e.Delta.Y;
        if (delta == 0 || (!sideways && Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y)))
        {
            return false;
        }

        if (e.Precise)
        {
            // A trackpad sends many small moves: one step for each line's worth of them.
            _wheeled += delta;
            if (Math.Abs(_wheeled) < 16)
            {
                return true;
            }

            delta = _wheeled;
            _wheeled = 0;
        }
        if (StepBy(Math.Sign(delta), e.Modifiers, ChangeReason.Wheel, PointerKind.Mouse) == Outcome.Applied)
        {
            Commit(ChangeReason.Wheel, _value.Peek(), PointerKind.Mouse);
        }

        return true;
    }

    // ---------------------------------------------------------------- stepper buttons

    Node Stepper(Node node, int direction)
    {
        node.Role(Role.Button).Label(direction > 0 ? "Increase" : "Decrease");
        node.OnClick(e => Clicked(direction, e));
        node.Focusable(false).KeepsFocus();
        node.Disabled(() => StepperDisabled(direction));
        node.OnMouseDown(e => HoldStart(node, direction, e));
        node.OnMouseUp(_ => HoldEnd());
        node.OnHover(over => HoldOver(node, over));
        if (ReadOnly is not null || Required is not null)
        {
            node.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        }

        return node;
    }

    bool StepperDisabled(int direction) =>
        IsDisabled() || (_value.Value is { } v && (direction > 0 ? Max is { } max && v >= max : Min is { } min && v <= min));

    static ChangeReason PressReason(int direction) => direction > 0 ? ChangeReason.IncrementPress : ChangeReason.DecrementPress;

    // A press from the keyboard or assistive technology, or a tap too short to start a hold: one step.
    void Clicked(int direction, in ClickEvent e)
    {
        bool pressed = _pressed;
        _pressed = false;
        if (pressed && _holdTicked)
        {
            return;   // the hold stepped already
        }

        Click(direction, e.Modifiers, e.Pointer);
    }

    void Click(int direction, Modifiers modifiers, PointerKind? pointer)
    {
        if (Inert())
        {
            return;
        }

        var reason = PressReason(direction);
        TakeTyped(reason, pointer);
        if (StepBy(direction, modifiers, reason, pointer) == Outcome.Applied)
        {
            Commit(reason, _value.Peek(), pointer);
        }
    }

    // Before a button steps, what was typed becomes the value (clamped, not snapped), so the step starts from it.
    void TakeTyped(ChangeReason reason, PointerKind? pointer)
    {
        if (!_textDirty)
        {
            return;
        }

        _textDirty = false;
        if ((_typedReads ? Request(_typed, reason, pointer) : Outcome.Unchanged) != Outcome.Applied)
        {
            WriteText(_value.Peek());
        }
    }

    void HoldStart(Node button, int direction, in MouseDownEvent e)
    {
        if (e.Button != MouseButton.Left || Inert())
        {
            return;
        }

        _pressed = true;
        _holdTicked = false;
        var reason = PressReason(direction);
        TakeTyped(reason, e.Pointer);
        _lastChanged = null;
        _holding = true;
        _holdDirection = direction;
        _holdModifiers = e.Modifiers;
        _holdPointer = e.Pointer;
        _holdButton = button;
        _hold ??= Ticker(HoldTick);
        if (e.Pointer == PointerKind.Mouse)
        {
            // The caret goes to the field, at the end, as a mouse steps; a finger leaves the keyboard down.
            if (_input.IsAlive && _input.CanFocus)
            {
                if (!_input.IsFocused)
                {
                    _input.Focus();
                }

                _input.Select(int.MaxValue, int.MaxValue);
            }
            HoldTick();
        }
        else
        {
            _hold.Start(TouchSettle);   // a finger settles first: a tap is a click, not a hold
        }
    }

    void HoldTick()
    {
        if (!_holding)
        {
            return;
        }

        bool first = !_holdTicked;
        _holdTicked = true;
        if (StepBy(_holdDirection, _holdModifiers, PressReason(_holdDirection), _holdPointer) != Outcome.Applied)
        {
            _hold?.Stop();   // at an end, or refused: the hold stops stepping, and still commits when let go
            return;
        }
        if (first)
        {
            _hold!.Start(HoldDelay, HoldPeriod);
        }
    }

    void HoldEnd()
    {
        if (!_holding)
        {
            return;
        }

        _holding = false;
        _hold?.Stop();
        if (_holdTicked)
        {
            Commit(PressReason(_holdDirection), _lastChanged ?? _value.Peek(), _holdPointer);
        }
    }

    // Leaving the button pauses a hold; coming back resumes it.
    void HoldOver(Node button, bool over)
    {
        if (!_holding || !_holdTicked || button != _holdButton)
        {
            return;
        }

        if (!over)
        {
            _hold?.Stop();
        }
        else
        {
            _hold?.Start(HoldDelay, HoldPeriod);
        }
    }

    // ---------------------------------------------------------------- scrubbing

    void ScrubStart(in MouseDownEvent e)
    {
        if (e.Button != MouseButton.Left || Inert())
        {
            return;
        }

        if (e.Pointer == PointerKind.Mouse && _input.IsAlive && _input.CanFocus)
        {
            if (!_input.IsFocused)
            {
                _input.Focus();
            }

            _input.Select(int.MaxValue, int.MaxValue);
        }
        _scrubAt = e.Position;
        _scrubbed = 0;
        _lastChanged = null;
        _scrubbing.Set(true);
    }

    void ScrubMove(in MouseMoveEvent m, bool vertical, float sensitivity)
    {
        if (!_scrubbing.Peek())
        {
            return;
        }
        // Up counts as more on a vertical area.
        float moved = vertical ? _scrubAt.Y - m.Position.Y : m.Position.X - _scrubAt.X;
        _scrubAt = m.Position;
        _scrubbed += moved;
        if (Math.Abs(_scrubbed) < Math.Max(sensitivity, 0.001f) || Inert())
        {
            return;
        }

        double steps = _scrubbed;
        _scrubbed = 0;
        StepBy(steps, m.Modifiers, ChangeReason.Scrub, m.Pointer);
    }

    void ScrubEnd()
    {
        if (!_scrubbing.Peek())
        {
            return;
        }

        _scrubbing.Set(false);
        Commit(ChangeReason.Scrub, _lastChanged ?? _value.Peek(), PointerKind.Mouse);
    }
}
