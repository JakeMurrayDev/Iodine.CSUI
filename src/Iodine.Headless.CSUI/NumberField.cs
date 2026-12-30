using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A field for a number: a text field that takes only what could be a number in its <see cref="Format"/>, with
/// buttons that step it up and down, the arrow keys, optionally the wheel, and an area that scrubs it.
/// <code>
/// var qty = new NumberField(1) { Min = 0, Max = 99 };
/// qty.Root(Div().FlexRow().Children(
///     qty.Decrement(Box(24).Child(Text("−"))),
///     qty.Input(TextField()),
///     qty.Increment(Box(24).Child(Text("+")))));
/// </code>
/// </summary>
/// <remarks>
/// <para>Its value is a <c>double?</c>, <see langword="null"/> when empty. The stepper buttons repeat while held, and
/// the scrub area steps the value as the pointer drags across it.</para>
/// <para>Each change is asked of <see cref="OnChange"/> first, with its cause, and can be refused. <see cref="OnCommit"/>
/// hears the value an interaction settled on: when the field is left, after a key's or a click's step, and when a hold
/// or a scrub is let go; never while typing.</para>
/// <para>Typed text stays as typed while the field has focus (the value follows it when it reads as a number); leaving
/// the field, or a step, shows the value in the format again.</para>
/// </remarks>
public sealed class NumberField
{
    enum Outcome : byte { Unchanged, Applied, Canceled }

    const double SafeInteger = 9007199254740991;
    static readonly TimeSpan HoldDelay = TimeSpan.FromMilliseconds(400), HoldPeriod = TimeSpan.FromMilliseconds(60),
        TouchSettle = TimeSpan.FromMilliseconds(50);

    readonly Signal<double?> _value;
    readonly Signal<bool> _scrubbing = Signal(false);
    Node _input;
    readonly Signal<Node> _inputShown = Signal<Node>(default);
    string _symbols = "";

    bool _textDirty;
    bool _pending;
    double? _typed;
    bool _typedReads, _typedEmpty;
    double? _lastChanged;

    Ticker? _hold;
    bool _holding, _holdTicked, _pressed;
    int _holdDirection;
    Modifiers _holdModifiers;
    PointerKind _holdPointer;
    byte _holdFinger, _scrubFinger;
    Node _holdButton;

    float _scrubbed;
    float _scrubAt, _scrubFelt;

    /// <summary>How far a finger scrubs between two steps it feels, in logical pixels: a step can be as small as a pixel.</summary>
    const float FeltTravel = 12;

    double _wheeled;

    /// <summary>Initializes a new instance of the <see cref="NumberField"/> class.</summary>
    /// <param name="defaultValue">The value the field starts with, or <see langword="null"/> for empty.</param>
    /// <remarks>The field keeps its own value.</remarks>
    public NumberField(double? defaultValue = null) : this(Signal(defaultValue)) { }

    /// <summary>Initializes a new instance of the <see cref="NumberField"/> class.</summary>
    /// <param name="value">The signal holding the field's value, which the field reads and sets.</param>
    public NumberField(Signal<double?> value) => _value = value;

    /// <summary>Gets the value, read as a signal.</summary>
    /// <value>The value, or <see langword="null"/> when the field is empty.</value>
    public double? Value => _value.Value;

    /// <summary>Gets a value indicating whether the scrub area is being dragged, read as a signal.</summary>
    /// <value><see langword="true"/> if the scrub area is being dragged; otherwise, <see langword="false"/>.</value>
    public bool Scrubbing => _scrubbing.Value;

    /// <summary>Gets or initializes the least value; steps and typing stop there.</summary>
    /// <value>The least value, or <see langword="null"/> for none.</value>
    /// <remarks>With no least value, values stay above -(2^53 - 1), past which a double can't hold every integer.</remarks>
    public double? Min { get; init; }

    /// <summary>Gets or initializes the greatest value; steps and typing stop there.</summary>
    /// <value>The greatest value, or <see langword="null"/> for none.</value>
    /// <remarks>With no greatest value, values stay below 2^53 - 1, past which a double can't hold every integer.</remarks>
    public double? Max { get; init; }

    /// <summary>Gets or initializes what a step adds or takes away.</summary>
    /// <value>The step. The default is 1.</value>
    /// <remarks>
    /// A sum that only binary fractions make inexact comes back to the decimal it stands for: 0.1 + 0.7 gives 0.8.
    /// </remarks>
    public double Step { get; init; } = 1;

    /// <summary>Gets or initializes the step taken with Alt (Option) held.</summary>
    /// <value>The step. The default is 0.1.</value>
    public double SmallStep { get; init; } = 0.1;

    /// <summary>Gets or initializes the step taken with Shift held.</summary>
    /// <value>The step. The default is 10.</value>
    public double LargeStep { get; init; } = 10;

    /// <summary>Gets or initializes a value indicating whether a step lands on a multiple of the step from <see cref="Min"/> (or 0).</summary>
    /// <value>
    /// <see langword="true"/> if a step lands on a multiple of the step; otherwise, <see langword="false"/>, and a step
    /// adds the step to what is there. The default is <see langword="false"/>.
    /// </value>
    /// <remarks>
    /// A snapped step goes to the next multiple in its direction: from 5.5, up goes to 6 and down to 5.
    /// </remarks>
    public bool SnapOnStep { get; init; }

    /// <summary>Gets or initializes a value indicating whether a typed value may lie outside <see cref="Min"/> and <see cref="Max"/>.</summary>
    /// <value><see langword="true"/> if a typed value may lie outside the range; otherwise, <see langword="false"/>.</value>
    /// <remarks>Steps still stop at <see cref="Min"/> and <see cref="Max"/>.</remarks>
    public bool AllowOutOfRange { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the wheel steps the value while the field has focus and the pointer
    /// is over it.
    /// </summary>
    /// <value>
    /// <see langword="true"/> if the wheel steps the value; otherwise, <see langword="false"/>. The default is
    /// <see langword="false"/>.
    /// </value>
    /// <remarks>A trackpad steps once for each 16 px it moves.</remarks>
    public bool AllowWheelScrub { get; init; }

    /// <summary>Gets or initializes how the value is shown and typed.</summary>
    /// <value>The format. The default is <see cref="NumberFormat.Decimal"/>.</value>
    public NumberFormat Format { get; init; } = NumberFormat.Decimal;

    /// <summary>Gets or initializes a function, read as a signal, that says whether the field is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the field is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A disabled field takes no focus, typing, steps or scrubbing.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the field is read-only.</summary>
    /// <value>A function returning <see langword="true"/> while the field is read-only, or <see langword="null"/> if it never is.</value>
    /// <remarks>A read-only field's text can be focused and selected, but nothing changes it.</remarks>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>
    /// Gets or initializes a function, read as a signal, that says whether a value must be given before the field's form
    /// is sent.
    /// </summary>
    /// <value>A function returning <see langword="true"/> while a value is required, or <see langword="null"/> if it never is.</value>
    /// <remarks>It is said to assistive technology.</remarks>
    public Func<bool>? Required { get; init; }

    /// <summary>
    /// Gets or initializes the handler asked before the value changes, with the value it would take (already clamped and
    /// rounded) and why.
    /// </summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// The details say whether the value was typed (<see cref="ChangeReason.InputChange"/>,
    /// <see cref="ChangeReason.InputPaste"/>, <see cref="ChangeReason.InputClear"/>), taken as the field was left
    /// (<see cref="ChangeReason.InputBlur"/>), or stepped by a key, a stepper, the wheel or a scrub. A step's
    /// <see cref="ChangeDetails.Direction"/> says which way. Canceling the details keeps the value; refusing a typed
    /// change refuses the edit. A typed value is asked about even when it comes to the value there, as 1000 typed into a
    /// field held at its maximum.
    /// </remarks>
    public ChangeHandler<double?>? OnChange { get; init; }

    /// <summary>Gets or initializes the handler told of the value an interaction settled on.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// It is told when the field is left, after a key's or a click's step, and when a hold or a scrub is let go; never
    /// while typing.
    /// </remarks>
    public CommitHandler<double?>? OnCommit { get; init; }

    /// <summary>Makes a node the field's root: it has the field's states, for its styles.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node) => Mirror(node);

    /// <summary>Makes a node the group holding the field's input and buttons.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Group(Node node) => Mirror(node.Role(Role.Group));

    /// <summary>
    /// Makes a text field the input: it shows the value in the format, takes only what could be a number, and steps with
    /// the arrow keys.
    /// </summary>
    /// <param name="field">The text field, made without a value of its own (<c>TextField()</c>).</param>
    /// <returns>The field.</returns>
    /// <remarks>
    /// <para>The input is the field's only Tab stop. Up and Down step; Home and End go to <see cref="Min"/> and
    /// <see cref="Max"/> when there are such.</para>
    /// <para>Typed characters must be digits or the format's symbols, and a sign, decimal point, percent or currency
    /// symbol can't be typed twice, unless the one there is typed over. Pasted text that isn't a number is refused.</para>
    /// <para>Leaving the field takes what was typed (rounded, if the format rounds), commits it, and shows the value
    /// formatted. Text left that isn't a number stays as it is, and nothing is asked or committed.</para>
    /// <para>On a phone it brings up a number pad, or, since a number pad has no minus, the keyboard's digits where the number
    /// can be negative: set <see cref="Min"/> to 0 for one that can't. <c>Traits</c> on the returned field asks for another.</para>
    /// </remarks>
    public Node Input(Node field)
    {
        _input = field;
        _inputShown.Value = field;
        bool negatives = Min is not { } min || min < 0 || AllowOutOfRange;
        _symbols = Format.TypableSymbols(negatives);
        field.Traits(keyboard: negatives ? TextKeyboard.Punctuation : Format.MaximumFractionDigits == 0 ? TextKeyboard.Digits : TextKeyboard.Decimal);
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

    /// <summary>Makes a node the button that steps up: pressed, it steps once; held, it repeats.</summary>
    /// <param name="node">The button.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>Held, the button steps at once, again after 400 ms and then every 60 ms; the pointer leaving it pauses the
    /// hold, and coming back resumes it. A hold that reaches an end, or whose step is refused, stops stepping, and still
    /// commits when let go. A touch settles for 50 ms first, so a tap is one step.</para>
    /// <para>The button takes no focus. Pressed with a mouse, it puts the caret at the end of the field. Before it steps,
    /// what was typed becomes the value (clamped, not snapped), so the step starts from it. The button is disabled at
    /// <see cref="Max"/>.</para>
    /// </remarks>
    public Node Increment(Node node) => Stepper(node, 1);

    /// <summary>Makes a node the button that steps down: pressed, it steps once; held, it repeats.</summary>
    /// <param name="node">The button.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The button behaves as <see cref="Increment"/>'s does, the other way, and is disabled at <see cref="Min"/>.
    /// </remarks>
    public Node Decrement(Node node) => Stepper(node, -1);

    /// <summary>Makes a node an area that scrubs the value: dragging across it steps the value.</summary>
    /// <param name="node">The area.</param>
    /// <param name="direction">The axis the pointer moves along: right, or up on a vertical area, is more.</param>
    /// <param name="pixelSensitivity">How many pixels the pointer must move before the value steps.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Once the pointer has moved <paramref name="pixelSensitivity"/> pixels, the value moves a step for each pixel of
    /// it. The area carries <see cref="NodeStates.Dragging"/> while it scrubs, and a label inside it may make it the
    /// field's handle.
    /// </remarks>
    public Node ScrubArea(Node node, Orientation direction = Orientation.Horizontal, float pixelSensitivity = 2)
    {
        node.Role(Role.Generic);
        node.OnMouseDown(e => ScrubStart(e));
        node.OnPan(e => ScrubMove(e, direction == Orientation.Vertical, pixelSensitivity), direction);
        node.OnMouseUp(ScrubEnd);
        node.State(NodeStates.Dragging, () => _scrubbing.Value);
        return Mirror(node);
    }

    /// <summary>Steps up from code, as a press of the increment button would.</summary>
    /// <param name="modifiers">The modifier keys to step as if held: Shift for <see cref="LargeStep"/>, Alt for <see cref="SmallStep"/>.</param>
    /// <remarks><see cref="OnChange"/> is asked, and can cancel.</remarks>
    public void Increase(Modifiers modifiers = Modifiers.None) => Click(1, modifiers, null);

    /// <summary>Steps down from code, as a press of the decrement button would.</summary>
    /// <param name="modifiers">The modifier keys to step as if held: Shift for <see cref="LargeStep"/>, Alt for <see cref="SmallStep"/>.</param>
    /// <remarks><see cref="OnChange"/> is asked, and can cancel.</remarks>
    public void Decrease(Modifiers modifiers = Modifiers.None) => Click(-1, modifiers, null);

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

    bool Inert()
    {
        using (UntrackScope())
        {
            return IsDisabled() || (ReadOnly is { } r && r());
        }
    }

    Outcome Request(double? requested, ChangeReason reason, PointerKind? pointer, Modifiers modifiers = Modifiers.None,
        int direction = 0, bool typed = false, bool wasDirty = false)
    {
        double? current = _value.Peek();
        double? next = requested is { } r ? Validate(r, clamp: !(typed && AllowOutOfRange)) : null;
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

    double Round(double value)
    {
        Span<char> text = stackalloc char[64];
        return Format.TryFormat(value, text, out int n) && Format.TryParse(text[..n], out var shown) ? shown : value;
    }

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
        _textDirty = false;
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
        _textDirty = true;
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
            outcome = Outcome.Canceled;
        }
        else
        {
            return true;
        }

        if (outcome != Outcome.Canceled)
        {
            return true;
        }

        _textDirty = wasDirty;
        return false;
    }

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
            return;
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

    Node Stepper(Node node, int direction)
    {
        node.Role(Role.Button).DefaultLabel(direction > 0 ? "Increase" : "Decrease").Controls(() => _inputShown.Value);
        node.OnClick(e => Clicked(direction, e));
        node.Focusable(false).KeepsFocus();
        node.Disabled(() => StepperDisabled(direction));
        node.OnMouseDown(e => HoldStart(node, direction, e));
        node.OnMouseUp(e => HoldEnd(e.PointerId));
        node.OnHover(over => HoldOver(node, over));
        node.OnPan(e => HoldMoved(node, e));
        if (ReadOnly is not null || Required is not null)
        {
            node.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        }

        return node;
    }

    bool StepperDisabled(int direction) =>
        IsDisabled() || (_value.Value is { } v && (direction > 0 ? Max is { } max && v >= max : Min is { } min && v <= min));

    static ChangeReason PressReason(int direction) => direction > 0 ? ChangeReason.IncrementPress : ChangeReason.DecrementPress;

    void Clicked(int direction, in ClickEvent e)
    {
        bool pressed = _pressed;
        _pressed = false;
        if (pressed && _holdTicked)
        {
            return;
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
        if (e.Button != MouseButton.Left || _holding && e.PointerId != _holdFinger || Inert())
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
        _holdFinger = e.PointerId;
        _holdButton = button;
        _hold ??= Ticker(HoldTick);
        if (e.Pointer == PointerKind.Mouse)
        {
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
            _hold.Start(TouchSettle);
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
            _hold?.Stop();
            return;
        }
        if (first)
        {
            _hold!.Start(HoldDelay, HoldPeriod);
        }
    }

    void HoldEnd(byte pointer)
    {
        if (!_holding || pointer != _holdFinger)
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

    /// <summary>A finger hovers nothing, so its moves say whether it is still on the button. It drags nothing here.</summary>
    bool HoldMoved(Node button, in PanEvent e)
    {
        if (e.Pointer != PointerKind.Touch || !_holding || e.PointerId != _holdFinger || e.Phase != PanPhase.Began)
        {
            return false;
        }

        if (!button.WindowBounds().Box.Contains(e.Position))
        {
            _hold!.Stop();
        }
        else if (!_hold!.IsRunning)
        {
            _hold.Start(_holdTicked ? HoldDelay : TouchSettle, _holdTicked ? HoldPeriod : default);
        }

        return false;
    }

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

    void ScrubStart(in MouseDownEvent e)
    {
        if (e.Button != MouseButton.Left || _scrubbing.Peek() && e.PointerId != _scrubFinger || Inert())
        {
            return;
        }

        _scrubFinger = e.PointerId;
        if (e.Pointer == PointerKind.Mouse && _input.IsAlive && _input.CanFocus)
        {
            if (!_input.IsFocused)
            {
                _input.Focus();
            }

            _input.Select(int.MaxValue, int.MaxValue);
        }
        _scrubAt = 0;
        _scrubbed = 0;
        _scrubFelt = 0;
        _lastChanged = null;
        _scrubbing.Set(true);
        Haptics.Expect(e.Pointer, Haptic.Selection);
    }

    bool ScrubMove(in PanEvent m, bool vertical, float sensitivity)
    {
        if (!_scrubbing.Peek() || m.PointerId != _scrubFinger)
        {
            return false;
        }

        float at = vertical ? -m.Moved.Y : m.Moved.X;
        _scrubbed += at - _scrubAt;
        _scrubAt = at;
        if (Math.Abs(_scrubbed) < Math.Max(sensitivity, 0.001f) || Inert())
        {
            return true;
        }

        double steps = _scrubbed;
        _scrubbed = 0;
        if (StepBy(steps, m.Modifiers, ChangeReason.Scrub, m.Pointer) == Outcome.Applied && MathF.Abs(at - _scrubFelt) >= FeltTravel)
        {
            _scrubFelt = at;
            Haptics.Answer(m.Pointer, Haptic.Selection);
        }

        return true;
    }

    void ScrubEnd(MouseUpEvent e)
    {
        if (!_scrubbing.Peek() || e.PointerId != _scrubFinger)
        {
            return;
        }

        _scrubbing.Set(false);
        if (e.IsCanceled && _lastChanged is null)
        {
            return;
        }

        Commit(ChangeReason.Scrub, _lastChanged ?? _value.Peek(), PointerKind.Mouse);
    }
}
